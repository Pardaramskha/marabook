using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LES BOUTONS FLOTTANTS D'UN ÉCRIT (02/12/2026, Rémi) :
    /// — « Annoter », au bord droit de la page, à la hauteur de la sélection :
    ///   le raccourci du grand bouton de l'onglet Révision (Pages et Brouillon,
    ///   jamais en mode calme) ;
    /// — « Retour en haut », en bas à gauche de la fenêtre de l'écrit, dès
    ///   qu'on est descendu plus bas que la première page.
    /// — « Recentrer la page » (11/12/2026, Rémi), à côté de « Retour en haut »,
    ///   dès que la main (clic molette) a laissé la page décentrée ou dans le vide.
    /// Tous habillés par le skin (fond de barre, arrondi réglé, bouton
    /// calme du jeu), et jamais focalisables : le clavier reste au texte.</summary>
    public partial class EditorView
    {
        private Border _topFloat, _annotateFloat, _centreFloat;
        private Panel _centreSlot;
        private TranslateTransform _centreSlide;
        private DispatcherTimer _centreHide;
        private bool _centreWanted;
        private Panel _topSlot;                 // la fenêtre par où « Retour en haut » monte du bord du bas
        private TranslateTransform _topSlide;
        private DispatcherTimer _topHide;
        private bool _topWanted;

        private const int TopSlideMs = 180;
        private const double TopBottomGap = 26;  // dégagé de l'ascenseur du bas
        private const double FrameLine = 1;      // le filet du cadre

        internal Border TopFloatForProbe { get { return _topFloat; } }
        internal Border AnnotateFloatForProbe { get { return _annotateFloat; } }
        internal Border CentreFloatForProbe { get { return _centreFloat; } }
        internal bool CentreFloatWantedForProbe { get { return _centreWanted; } }
        internal void SetDraftForProbe(bool draft) { SetDraftView(draft); }
        internal bool DraftForProbe { get { return _draftView; } }
        internal BinderItem ItemForProbe { get { return _item; } }

        private static Border FloatingButton(string icon, string tooltip, string tag, double size, Action run)
        {
            // LE BOUTON REMPLIT SON CADRE (02/12, Rémi) : plus de marge entre les deux — le survol
            // couvre tout le bouton, à l'arrondi du cadre (moins son filet), au lieu d'un carré au milieu.
            var corner = Skin.Corner(8);
            var button = Buttons.Icon(icon, null, size + 4, Buttons.Look.Calm);
            button.Tag = tag;
            button.CornerRadius = new CornerRadius(Math.Max(0, corner.TopLeft - FrameLine));
            button.Click += delegate { run(); };
            var frame = new Border
            {
                Child = button,
                Tag = tag,
                CornerRadius = corner,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(FrameLine),
                BoxShadow = BoxShadows.Parse("0 2 8 0 #38000000"),
                ClipToBounds = false
            };
            Skin.Bar(frame); // le fond des barres : opaque sous « modern », le verre ou le métal d'un skin
            ToolTip.SetTip(frame, tooltip);
            // À droite du bouton, flèche de côté pointée sur lui (Theme.TipFace la retourne pour ce placement).
            ToolTip.SetPlacement(frame, PlacementMode.Right);
            ToolTip.SetHorizontalOffset(frame, 4);
            ToolTip.SetVerticalOffset(frame, 0);
            return frame;
        }

        /// <summary>Pose « Retour en haut » sur l'hôte de la surface (appelé une fois, à la construction).</summary>
        private void BuildFloating(Grid centerHost)
        {
            _topFloat = FloatingButton("arrow-up-bold", "Retour en haut", "float-top", Buttons.Bar, delegate
            {
                if (ComposedActive) _composed.ScrollToTop(true);
            });
            // En bas à GAUCHE (02/12, Rémi), dégagé de la règle verticale et de l'ascenseur du bas. Il MONTE
            // du bord du bas (02/12, Rémi : un glissement plutôt qu'une apparition) : une fenêtre qui rogne,
            // collée au bas de l'écrit, et le bouton qui y glisse — la place autour de lui est celle de son ombre.
            _topFloat.HorizontalAlignment = HorizontalAlignment.Left;
            _topFloat.VerticalAlignment = VerticalAlignment.Bottom;
            _topFloat.Margin = new Thickness(RulerView.Thickness + 12, 12, 12, TopBottomGap);
            _topSlot = SlideSlot(_topFloat, "float-top-slot", out _topSlide);
            centerHost.Children.Add(_topSlot);

            // « Recentrer la page » (11/12, Rémi) : à droite de « Retour en haut », à place fixe — il monte
            // du bord du bas comme lui, dès que la main a décentré la page ou l'a tirée dans le vide.
            _centreFloat = FloatingButton("crosshair", "Recentrer la page", "float-centre", Buttons.Bar, delegate
            {
                if (ComposedActive) _composed.Recentre();
            });
            _centreFloat.HorizontalAlignment = HorizontalAlignment.Left;
            _centreFloat.VerticalAlignment = VerticalAlignment.Bottom;
            _centreFloat.Margin = new Thickness(RulerView.Thickness + 12 + Buttons.Bar + 4 + 2 * FrameLine + 8, 12, 12, TopBottomGap);
            _centreSlot = SlideSlot(_centreFloat, "float-centre-slot", out _centreSlide);
            centerHost.Children.Add(_centreSlot);

            _annotateFloat = FloatingButton("add-annotation", Ui.WithKeys("Annoter la sélection", "add-annotation"), "float-annotate", Buttons.Compact, delegate
            {
                CreateAnnotation();
            });
        }

        /// <summary>La fenêtre qui rogne, collée au bas de l'écrit, par où un bouton flottant monte du
        /// bord du bas — et le glissement du bouton, d'abord caché sous le bord.</summary>
        private static Panel SlideSlot(Border floating, string tag, out TranslateTransform slide)
        {
            floating.IsVisible = false;
            slide = new TranslateTransform(0, TopSlideFrom);
            slide.Transitions = new Avalonia.Animation.Transitions
            {
                new Avalonia.Animation.DoubleTransition { Property = TranslateTransform.YProperty, Duration = TimeSpan.FromMilliseconds(TopSlideMs), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }
            };
            floating.RenderTransform = slide;
            var slot = new Panel
            {
                Tag = tag,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                ClipToBounds = true
            };
            slot.Children.Add(floating);
            return slot;
        }

        /// <summary>« Retour en haut » ne se montre que plus bas que la première page.</summary>
        private void SyncTopFloat()
        {
            if (_topFloat == null) return;
            var wanted = _item != null && !_calm && ComposedActive && _composed.BelowFirstPage;
            SlideFloat(_topFloat, _topSlide, wanted, ref _topWanted, ref _topHide, delegate { return _topWanted; });
            SyncCentreFloat();
        }

        /// <summary>« Recentrer la page » ne se montre que si la main a laissé la page ailleurs qu'à sa place.</summary>
        private void SyncCentreFloat()
        {
            if (_centreFloat == null) return;
            var wanted = _item != null && !_calm && ComposedActive && _composed.PanOffCentre;
            SlideFloat(_centreFloat, _centreSlide, wanted, ref _centreWanted, ref _centreHide, delegate { return _centreWanted; });
        }

        private static void SlideFloat(Border floating, TranslateTransform slide, bool wanted, ref bool current, ref DispatcherTimer hide, Func<bool> stillWanted)
        {
            if (wanted == current) return;
            current = wanted;
            if (hide != null) hide.Stop();
            if (!Marabook.Settings.AppSettings.Animations)
            {
                // Sans animations (Préférences) : il paraît et s'efface sur place.
                slide.Y = wanted ? 0 : TopSlideFrom;
                floating.IsVisible = wanted;
                return;
            }
            if (wanted)
            {
                floating.IsVisible = true;
                // Au tour suivant : le bouton, tout juste rendu visible, part bien d'en bas.
                Ui.Post(DispatcherPriority.Render, new Action(delegate { if (stillWanted()) slide.Y = 0; }));
                return;
            }
            // Il redescend sous le bord, puis s'efface pour de bon (plus de survol, plus d'infobulle).
            slide.Y = TopSlideFrom;
            if (hide == null)
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TopSlideMs + 20) };
                timer.Tick += delegate
                {
                    timer.Stop();
                    if (!stillWanted()) floating.IsVisible = false;
                };
                hide = timer;
            }
            hide.Start();
        }

        /// <summary>D'où part « Retour en haut » : assez bas pour être tout entier sous le bord, ombre comprise.</summary>
        private const double TopSlideFrom = Buttons.Bar + 4 + 2 * FrameLine + TopBottomGap + 12;
        internal bool TopFloatRestingForProbe { get { return _topFloat.IsVisible && _topSlide.Y == 0; } }

        private const double AnnotateSide = Buttons.Compact + 4 + 2 * FrameLine; // le bouton, qui remplit son cadre, et le filet

        /// <summary>La largeur que la couche des bulles garde À DEMEURE pour le bouton « Annoter » : il est à
        /// cheval sur le bord de la page, et la colonne rogne ce qui la dépasse — sans cette réserve il
        /// serait coupé en deux, et sourd au clic. Réservée en permanence (pas à la première sélection) :
        /// les pages, centrées, ne sautent donc pas quand il paraît. Zéro sans écrit, ou en mode calme.</summary>
        private double FloatRoom()
        {
            if (_item == null || _calm || _composed == null || !ComposedActive || _composed.ReadOnly) return 0;
            var right = _composed.PagesRightX();
            return right <= 0 ? 0 : right + AnnotateSide / 2 + 3;
        }

        /// <summary>Pose (ou retire) le bouton « Annoter » : dans la couche des bulles, à cheval sur le
        /// bord droit de la page, à la hauteur de la ligne du caret — tant qu'un passage est
        /// sélectionné. La couche est vidée à chaque repose des bulles : on l'y remet alors.</summary>
        private void PlaceAnnotateFloat()
        {
            if (_annotateFloat == null || _composed == null) return;
            var layer = _composed.AnnotationBubbleLayer;
            double y = 0, height = 0;
            var wanted = _item != null && !_calm && ComposedActive && !_composed.ReadOnly
                && _composed.SelectionLine(out y, out height);
            if (!wanted)
            {
                if (_annotateFloat.Parent != null) layer.Children.Remove(_annotateFloat);
                return;
            }
            // L'infobulle suit le raccourci du moment (il se règle dans les Préférences).
            ToolTip.SetTip(_annotateFloat, Ui.WithKeys("Annoter la sélection", "add-annotation"));
            var side = AnnotateSide;
            var left = _composed.PagesRightX() - side / 2;
            if (layer.Width < FloatRoom()) layer.Width = FloatRoom(); // le format de page a changé depuis la dernière pose des bulles
            var top = Math.Max(0, y + (height - side) / 2);
            if (_annotateFloat.Parent == null) layer.Children.Add(_annotateFloat);
            else if (layer.Children.IndexOf(_annotateFloat) != layer.Children.Count - 1)
            {
                layer.Children.Remove(_annotateFloat); // au-dessus des bulles
                layer.Children.Add(_annotateFloat);
            }
            Canvas.SetLeft(_annotateFloat, left);
            Canvas.SetTop(_annotateFloat, top);
        }

        /// <summary>Retient sur l'écrit ouvert où on le laisse (avant un enregistrement).</summary>
        public void RememberView()
        {
            if (_composed != null && ComposedActive) _composed.RememberView();
        }
    }
}
