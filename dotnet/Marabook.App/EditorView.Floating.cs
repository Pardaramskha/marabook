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
    /// Tous deux habillés par le skin (fond de barre, arrondi réglé, bouton
    /// calme du jeu), et jamais focalisables : le clavier reste au texte.</summary>
    public partial class EditorView
    {
        private Border _topFloat, _annotateFloat;

        internal Border TopFloatForProbe { get { return _topFloat; } }
        internal Border AnnotateFloatForProbe { get { return _annotateFloat; } }
        internal void SetDraftForProbe(bool draft) { SetDraftView(draft); }
        internal bool DraftForProbe { get { return _draftView; } }
        internal BinderItem ItemForProbe { get { return _item; } }

        private static Border FloatingButton(string icon, string tooltip, string tag, double size, Action run)
        {
            var button = Buttons.Icon(icon, null, size, Buttons.Look.Calm);
            button.Tag = tag;
            button.Click += delegate { run(); };
            var frame = new Border
            {
                Child = button,
                Tag = tag,
                Padding = new Thickness(2),
                CornerRadius = Skin.Corner(8),
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                BoxShadow = BoxShadows.Parse("0 2 8 0 #38000000"),
                ClipToBounds = false
            };
            Skin.Bar(frame); // le fond des barres : opaque sous « modern », le verre ou le métal d'un skin
            ToolTip.SetTip(frame, tooltip);
            ToolTip.SetPlacement(frame, PlacementMode.Right);
            ToolTip.SetHorizontalOffset(frame, 6);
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
            _topFloat.HorizontalAlignment = HorizontalAlignment.Left; // en bas à GAUCHE (02/12, Rémi), plus à droite
            _topFloat.VerticalAlignment = VerticalAlignment.Bottom;
            _topFloat.Margin = new Thickness(RulerView.Thickness + 12, 0, 0, 26); // dégagé de la règle verticale et de l'ascenseur du bas
            _topFloat.IsVisible = false;
            centerHost.Children.Add(_topFloat);

            _annotateFloat = FloatingButton("add-annotation", Ui.WithKeys("Annoter la sélection", "add-annotation"), "float-annotate", Buttons.Compact, delegate
            {
                CreateAnnotation();
            });
        }

        /// <summary>« Retour en haut » ne se montre que plus bas que la première page.</summary>
        private void SyncTopFloat()
        {
            if (_topFloat == null) return;
            var wanted = _item != null && !_calm && ComposedActive && _composed.BelowFirstPage;
            if (_topFloat.IsVisible != wanted) _topFloat.IsVisible = wanted;
        }

        private const double AnnotateSide = Buttons.Compact + 6; // le bouton, la marge et le filet de son cadre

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
