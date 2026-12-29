using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

using Marabook.Exchange;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>La vue d'un GABARIT de pages : deux pages en vis-à-vis (verso |
    /// recto) aux marges du livre, à leur vraie taille. Les quatre zones
    /// d'en-tête et de pied s'écrivent SUR la page ; la barre règle leur
    /// allure (gras, italique, police, taille, alignement).
    /// 29/12 : les réglages vivent dans un RUBAN à onglets, comme celui de
    /// l'éditeur (Texte, Variables, Position, Pages, Gabarit) ; l'en-tête et
    /// le folio peuvent se taire sur les pages vides.
    /// Refaite pour la 2.1.0 (28/12, Rémi) :
    ///   • le corps de la page porte un FAUX TEXTE composé avec les styles et
    ///     le format du livre — la maquette se juge sur une vraie page ;
    ///   • « Aperçu » montre le rendu final, variables remplies, sur la
    ///     première page d'un chapitre puis sur une double page ;
    ///   • on ZOOME (Ctrl+molette, − + « Ajuster » en bas à droite) ;
    ///   • tout s'ANNULE (Ctrl+Z) : chaque modification part dans
    ///     l'historique du projet (Edited) ;
    ///   • une zone garde la face du papier au survol comme au clavier
    ///     (classe « zone ») : elle fonçait, texte noir illisible ;
    ///   • les variables se posent d'un clic ; le recto se recopie en miroir
    ///     sur le verso, et l'inverse.</summary>
    public class TemplateView : Border
    {
        private BinderItem _item;   // the PageTemplate
        private BinderItem _book;   // its enclosing book (margins source)
        private Project _project;
        private readonly StackPanel _head;
        private readonly StackPanel _spread;
        private readonly ScrollViewer _scroll;
        private readonly LayoutTransformControl _scaler;
        private TextBox _focusedZone;
        private readonly List<TextBox> _zones = new List<TextBox>();
        private readonly List<TextBlock> _captions = new List<TextBlock>();
        private bool _loading;
        private ComboBox _sizeCombo;   // barre d'outils des zones
        private FontPicker _fontCombo; // le sélecteur partagé (0.50.0)
        private bool _syncingBar;
        private bool _preview;         // « Aperçu » : le rendu final, rien ne s'écrit
        private string _baseline;      // l'état du gabarit au dernier signalement (annulation)

        // Le zoom : 0 = ajusté à la place ; gardé d'un gabarit à l'autre.
        private static double _chosenZoom;
        private double _zoom = 1;
        private Size _spreadSize;
        private readonly StackPanel _zoomBar;
        private readonly TextBlock _zoomLabel;
        public const double MinZoom = 0.25, MaxZoom = 3;

        public event Action Changed;
        /// <summary>Une modification à porter à l'historique : (gabarit, état d'avant, état d'après).</summary>
        public event Action<BinderItem, string, string> Edited;
        /// <summary>Ctrl+Z / Ctrl+Y tapés dans une zone : vrai = annuler.</summary>
        public event Action<bool> HistoryRequested;

        public TemplateView()
        {
            Focusable = true;
            Skin.Ground(this); // Chrome.WindowBg, ou transparent sur le fond d'un skin (21/11)
            _head = new StackPanel { Margin = new Thickness(24, 12, 24, 8) };
            _spread = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 8, 24, 24) };
            _scaler = new LayoutTransformControl { Child = _spread, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            _scroll = new ScrollViewer
            {
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                [ScrollViewer.HorizontalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                Content = _scaler
            };
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(_scroll, 1);
            grid.Children.Add(_head);
            grid.Children.Add(_scroll);
            Child = grid;

            // Ctrl+molette : le zoom, avant que la page ne défile.
            AddHandler(PointerWheelChangedEvent, delegate(object sender, PointerWheelEventArgs e)
            {
                if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 || _item == null) return;
                e.Handled = true;
                SetZoom(_zoom * (e.Delta.Y > 0 ? 1.1 : 1 / 1.1));
            }, RoutingStrategies.Tunnel);
            _scroll.PropertyChanged += delegate(object sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == BoundsProperty && _chosenZoom <= 0) ApplyZoom();
            };

            // Le zoom (la barre d'état de la fenêtre l'héberge, en bas à droite, comme celui des pages).
            var zoomOut = new Button { Content = "−", Width = 22, Height = 20, Padding = new Thickness(0), Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Center, Tag = "template-zoom-out", [ToolTip.TipProperty] = "Dézoomer le gabarit (Ctrl+molette)" };
            zoomOut.Click += delegate { SetZoom(_zoom / 1.25); };
            var zoomIn = new Button { Content = "+", Width = 22, Height = 20, Padding = new Thickness(0), Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Center, Tag = "template-zoom-in", [ToolTip.TipProperty] = "Zoomer le gabarit (Ctrl+molette)" };
            zoomIn.Click += delegate { SetZoom(_zoom * 1.25); };
            _zoomLabel = new TextBlock { Width = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = Chrome.SoftText, Tag = "template-zoom-label" };
            var fit = new Button { Content = "Ajuster", Height = 20, Padding = new Thickness(8, 0, 8, 0), FontSize = 12, Focusable = false, Tag = "template-zoom-fit", [ToolTip.TipProperty] = "Ramener les pages à la place disponible" };
            fit.Click += delegate { _chosenZoom = 0; ApplyZoom(); };
            _zoomBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Tag = "template-zoom" };
            _zoomBar.Children.Add(zoomOut);
            _zoomBar.Children.Add(_zoomLabel);
            _zoomBar.Children.Add(zoomIn);
            _zoomBar.Children.Add(fit);
        }

        /// <summary>Le zoom du gabarit (− % + « Ajuster »), que la barre d'état héberge en bas à droite.</summary>
        public Control ZoomControls { get { return _zoomBar; } }

        public void Load(BinderItem item, Project project)
        {
            CommitZones(); // le gabarit d'avant, s'il restait une frappe en attente
            _zones.Clear();
            _item = item;
            _project = project;
            _book = item.EnclosingBook();
            _baseline = GabaritFile.Capture(item);
            Rebuild();
        }

        public void Clear()
        {
            CommitZones();
            StopCommitTimer();
            _item = null;
            _zones.Clear();
            _focusedZone = null;
            _head.Children.Clear();
            _spread.Children.Clear();
        }

        public bool ShowsItem(BinderItem item) { return _item == item; }

        /// <summary>Flushes every zone's rich content back into the model.</summary>
        public void CommitZones()
        {
            if (_item == null) return;
            StopCommitTimer();
            foreach (var zone in _zones) CommitZone(zone);
        }

        /// <summary>Un Ctrl+Z ou un Ctrl+Y vient de changer le gabarit : la vue
        /// se refait d'après le modèle — SANS rapporter ses zones, qui
        /// portent encore le texte d'avant.</summary>
        public void ReloadAfterHistory()
        {
            if (_item == null) return;
            StopCommitTimer();
            _zones.Clear();
            _baseline = GabaritFile.Capture(_item);
            Rebuild();
        }

        // ============================================================ zoom

        private void SetZoom(double zoom)
        {
            _chosenZoom = Math.Max(MinZoom, Math.Min(MaxZoom, zoom));
            ApplyZoom();
        }

        private double FitZoom()
        {
            var width = _scroll.Bounds.Width - 8;
            var height = _scroll.Bounds.Height - 8;
            if (width < 50 || height < 50 || _spreadSize.Width < 1 || _spreadSize.Height < 1) return 1;
            // Toute la largeur d'abord ; la hauteur seulement si elle ne coûte pas trop de lisibilité.
            var byWidth = width / _spreadSize.Width;
            var byHeight = height / _spreadSize.Height;
            var zoom = Math.Min(byWidth, Math.Max(byHeight, 0.6));
            return Math.Max(MinZoom, Math.Min(1.25, zoom));
        }

        private void ApplyZoom()
        {
            _zoom = _chosenZoom > 0 ? _chosenZoom : FitZoom();
            _scaler.LayoutTransform = new ScaleTransform(_zoom, _zoom);
            // Les légendes des pages gardent leur taille à l'écran, quel que soit le zoom.
            foreach (var caption in _captions) caption.FontSize = Math.Max(6, Math.Min(40, 12 / _zoom));
            _zoomLabel.Text = Math.Round(_zoom * 100).ToString("0") + " %";
        }

        internal double ZoomForProbe { get { return _zoom; } }
        internal void SetZoomForProbe(double zoom) { if (zoom <= 0) { _chosenZoom = 0; ApplyZoom(); } else SetZoom(zoom); }

        // ============================================================ build

        private PageSetup BookSetup()
        {
            if (_book != null && _book.Book != null) return _book.Book.Template;
            return _project != null ? _project.Page : new PageSetup();
        }

        private void Rebuild()
        {
            CommitZones();
            _head.Children.Clear();
            _spread.Children.Clear();
            _zones.Clear();
            _captions.Clear();
            _focusedZone = null;
            if (_item == null) return;
            _loading = true;
            try
            {
                _head.Children.Add(BuildTitleRow());
                _head.Children.Add(BuildRibbon());
                if (_preview)
                    _head.Children.Add(new TextBlock
                    {
                        Text = "Le rendu final : la première page d'un chapitre, puis une double page. Les variables sont remplies par un exemple ; « Modifier » rend les zones.",
                        Foreground = Chrome.SoftText,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 8, 0, 0)
                    });

                var setup = BookSetup().Clone();
                setup.ShowMarginGuides = !_preview;
                var composition = ComposeSample(setup, _preview);
                double width = 0, height = 0;
                if (_preview)
                {
                    _spread.Children.Add(BuildPage(setup, composition, 0, "Première page d'un chapitre", 28));
                    width += setup.PageWidthPx + 28 + 2;
                }
                _spread.Children.Add(BuildPage(setup, composition, 1, "Verso — page paire", 1));
                _spread.Children.Add(BuildPage(setup, composition, 2, "Recto — page impaire", 0));
                width += 2 * setup.PageWidthPx + 5 + 48;
                height = setup.PageHeightMm * PageSetup.PxPerMm + 40 + 32;
                _spreadSize = new Size(width, height);
            }
            finally
            {
                _loading = false;
            }
            ApplyZoom();
        }

        // ------------------------------------------------------------ le faux texte

        private static readonly string[] Lorem =
        {
            "Lorem ipsum dolor sit amet, consectetur adipiscing elit. Sed non risus. Suspendisse lectus tortor, dignissim sit amet, adipiscing nec, ultricies sed, dolor. Cras elementum ultrices diam. Maecenas ligula massa, varius a, semper congue, euismod non, mi.",
            "Proin porttitor, orci nec nonummy molestie, enim est eleifend mi, non fermentum diam nisl sit amet erat. Duis semper. Duis arcu massa, scelerisque vitae, consequat in, pretium a, enim. Pellentesque congue.",
            "Ut in risus volutpat libero pharetra tempor. Cras vestibulum bibendum augue. Praesent egestas leo in pede. Praesent blandit odio eu enim. Pellentesque sed dui ut augue blandit sodales. Vestibulum ante ipsum primis in faucibus orci luctus et ultrices posuere cubilia curae.",
            "Aliquam nibh. Mauris ac mauris sed pede pellentesque fermentum. Maecenas adipiscing ante non diam sodales hendrerit. Ut velit mauris, egestas sed, gravida nec, ornare ut, mi.",
            "Aenean ut orci vel massa suscipit pulvinar. Nulla sollicitudin. Fusce varius, ligula non tempus aliquam, nunc turpis ullamcorper nibh, in tempus sapien eros vitae ligula. Pellentesque rhoncus nunc et augue. Integer id felis.",
            "Curabitur aliquet pellentesque diam. Integer quis metus vitae elit lobortis egestas. Lorem ipsum dolor sit amet, consectetuer adipiscing elit. Morbi vel erat non mauris convallis vehicula. Nulla et sapien."
        };

        public const string SampleTitle = "Titre du chapitre";

        /// <summary>Le faux texte composé comme un écrit du livre : au moins
        /// trois pages (la première d'un chapitre, un verso, un recto). Avec
        /// decor, les en-têtes et pieds du gabarit sont dessinés (Aperçu) ;
        /// sinon le corps seul, les zones se posant par-dessus.</summary>
        private Composition ComposeSample(PageSetup setup, bool decor)
        {
            var styles = _project == null ? new StyleSheet() : _project.Styles.EffectiveFor(_item);
            var pageDecor = new PageDecor { Title = SampleTitle, BookTitle = SampleBookTitle(), SuppressFolio = true };
            if (decor)
            {
                pageDecor.HeaderRecto = _item.HeaderRecto;
                pageDecor.HeaderVerso = _item.HeaderVerso;
                pageDecor.FooterRecto = _item.FooterRecto;
                pageDecor.FooterVerso = _item.FooterVerso;
                pageDecor.HeaderGapMm = _item.HeaderGapMm;
                pageDecor.FooterGapMm = _item.FooterGapMm;
                pageDecor.HeaderHideFirst = _item.HeaderHideFirst;
                pageDecor.FooterHideFirst = _item.FooterHideFirst;
                pageDecor.HeaderHideEmpty = _item.HeaderHideEmpty;
                pageDecor.FooterHideEmpty = _item.FooterHideEmpty;
            }
            Composition composition = null;
            for (var rounds = 3; rounds <= 48; rounds *= 2)
            {
                var document = new TextDocument();
                var title = new TextParagraph { StyleId = "title2" };
                title.Runs.Add(new TextRun { Text = SampleTitle });
                document.Paragraphs.Add(title);
                for (var i = 0; i < rounds * Lorem.Length; i++)
                {
                    var paragraph = new TextParagraph();
                    paragraph.Runs.Add(new TextRun { Text = Lorem[i % Lorem.Length] });
                    document.Paragraphs.Add(paragraph);
                }
                var engine = new CompositionEngine(document, styles, setup, _project, true, new AvaloniaFontEngine());
                engine.FolioOffset = 12; // la première page est un recto (13) : puis un verso (14) et un recto (15)
                engine.DefaultDecor = pageDecor;
                engine.ComposeAll();
                composition = engine.Current;
                if (composition.Pages.Count >= 3) break;
            }
            // Un faux texte n'a pas de veuves à signaler : pas de pastille dans la marge.
            foreach (var page in composition.Pages) page.WidowMarks.Clear();
            return composition;
        }

        private string SampleBookTitle()
        {
            var title = _book == null ? null : BookInfo.TitleOf(_book);
            return string.IsNullOrEmpty(title) ? "Titre du livre" : title;
        }

        // ------------------------------------------------------------ l'en-tête de la vue

        private Control BuildTitleRow()
        {
            var row = new DockPanel();
            var titles = new StackPanel();
            titles.Children.Add(new TextBlock
            {
                Text = "Gabarit « " + _item.Title + " »",
                Foreground = Chrome.Ink,
                FontSize = 18,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            titles.Children.Add(new TextBlock
            {
                Text = Summary(),
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
                Tag = "template-summary"
            });
            row.Children.Add(titles);
            return row;
        }

        /// <summary>« Modifier » / « Aperçu » : à droite des onglets du ruban, là où
        /// l'éditeur porte Pages / Brouillon / Calme.</summary>
        private Control BuildModes()
        {
            var modes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 6, 0) };
            var edit = Buttons.TextToggle("Modifier", "Écrire les en-têtes et les pieds de page sur la maquette", Buttons.Compact);
            edit.Tag = "template-mode-edit";
            edit.IsChecked = !_preview;
            var preview = Buttons.TextToggle("Aperçu", "Le rendu final, variables remplies : la première page d'un chapitre, puis une double page", Buttons.Compact);
            preview.Tag = "template-mode-preview";
            preview.IsChecked = _preview;
            edit.Click += delegate { SetPreview(false); };
            preview.Click += delegate { SetPreview(true); };
            modes.Children.Add(edit);
            modes.Children.Add(preview);
            return modes;
        }

        /// <summary>« A5 · appliqué à 12 écrits » : le format du livre, et qui porte ce gabarit.</summary>
        private string Summary()
        {
            var used = 0;
            if (_project != null)
                foreach (var item in _project.AllItems())
                    if (item.PageTemplateId == _item.Id && !item.IsDescendantOf(_project.Trash)) used++;
            var format = "Pages " + ExportPages.Describe(BookSetup());
            return format + " · " + (used == 0 ? "appliqué à aucun écrit pour l'instant" : used == 1 ? "appliqué à 1 écrit" : "appliqué à " + used + " écrits");
        }

        private void SetPreview(bool preview)
        {
            if (_preview == preview) { Rebuild(); return; } // la bascule cliquée reste cochée
            CommitZones();
            _preview = preview;
            Rebuild();
        }

        internal bool PreviewForProbe { get { return _preview; } }
        internal void SetPreviewForProbe(bool preview) { SetPreview(preview); }

        // ------------------------------------------------------------ le ruban (29/12)

        private static int _ribbonTab; // l'onglet où l'on était : la vue se refait à chaque réglage
        private TabControl _ribbon;
        internal TabControl RibbonForProbe { get { return _ribbon; } }

        /// <summary>LE RUBAN DU GABARIT (2.1.0, 29/12, Rémi : « sépare les options de
        /// formatage dans plusieurs onglets à la manière du ruban de l'éditeur ») —
        /// le même gabarit d'onglets que l'éditeur de texte, « Modifier » / « Aperçu »
        /// à droite de la rangée :
        ///   • « Texte » : gras, italique, souligné, taille, police, alignement ;
        ///   • « Variables » : les puces à poser au curseur ;
        ///   • « Position » : l'écart de l'en-tête et du pied au corps, le miroir ;
        ///   • « Pages » : où l'en-tête et le pied se taisent — première page, pages vides ;
        ///   • « Gabarit » : la pastille de couleur.</summary>
        private Control BuildRibbon()
        {
            var tabs = new TabControl
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0)
            };
            tabs.Classes.Add("ribbon");
            tabs.ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel>(delegate { return new RibbonTabRow(); });
            tabs.Items.Add(new TabItem { Header = "Texte", Content = BuildTextTab() });
            tabs.Items.Add(new TabItem { Header = "Variables", Content = BuildVariablesTab() });
            tabs.Items.Add(new TabItem { Header = "Position", Content = BuildPositionTab() });
            tabs.Items.Add(new TabItem { Header = "Pages", Content = BuildPagesTab() });
            tabs.Items.Add(new TabItem { Header = "Gabarit", Content = BuildGabaritTab() });
            tabs.Tag = BuildModes(); // rendu par le gabarit du ruban, à droite des onglets
            tabs.SelectedIndex = Math.Max(0, Math.Min(tabs.Items.Count - 1, _ribbonTab));
            tabs.SelectionChanged += delegate(object sender, SelectionChangedEventArgs e)
            {
                if (ReferenceEquals(e.Source, tabs)) _ribbonTab = tabs.SelectedIndex; // pas la liste des tailles, qui remonte jusqu'ici
            };
            _ribbon = tabs;
            var bar = new Border
            {
                Child = tabs,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(8),
                Margin = new Thickness(0, 10, 0, 0),
                Tag = "template-ribbon"
            };
            Skin.Bar(bar); // le fond des barres : opaque sous « modern », le verre ou le métal d'un skin
            return bar;
        }

        /// <summary>Le contenu d'un onglet du ruban : une rangée, qui passe à la ligne si la vue est étroite.</summary>
        private static WrapPanel RibbonRow()
        {
            return new WrapPanel { Margin = new Thickness(10, 4, 10, 8), MinHeight = 30 };
        }

        private static Border RibbonRule()
        {
            return new Border { Width = 1, Height = 22, Background = Chrome.Border, Margin = new Thickness(9, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        }

        private static TextBlock RibbonHint(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 0, 0) };
        }

        /// <summary>« Gabarit » : la pastille de couleur, qui le repère dans la Pile et sur les tuiles.</summary>
        private Control BuildGabaritTab()
        {
            var row = RibbonRow();
            row.Children.Add(Label("Pastille :"));
            foreach (var swatch in ItemIcons.TintSwatches)
            {
                var value = swatch;
                var chip = new Border
                {
                    Width = 16,
                    Height = 16,
                    CornerRadius = new CornerRadius(8),
                    Margin = new Thickness(2, 0, 2, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = value == null
                        ? Brushes.Transparent
                        : new SolidColorBrush(Ink.Parse(value).ToColor()),
                    BorderBrush = _item.TemplateColor == value ? (IBrush)Chrome.Ink : Chrome.Border,
                    BorderThickness = new Thickness(_item.TemplateColor == value ? 2.2 : 1),
                    [ToolTip.TipProperty] = value == null ? "Aucune" : ColorPalette.Describe(value),
                    Cursor = new Cursor(StandardCursorType.Hand)
                };
                chip.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) {
                    _item.TemplateColor = value;
                    Rebuild();
                    RaiseChanged();
                };
                row.Children.Add(chip);
            }
            row.Children.Add(RibbonHint("La pastille repère le gabarit dans la Pile et sur les tuiles des écrits qui le portent."));
            return row;
        }

        /// <summary>« Position » : les écarts (mm), champs à la Adobe (▲▼ + valeur).
        /// CONTINUS : un décalage depuis la position centrée dans la marge — 0 =
        /// centré, positif = vers le bord de page, négatif = vers le corps. Puis
        /// le miroir recto ↔ verso.</summary>
        private Control BuildPositionTab()
        {
            var row = RibbonRow();
            row.Children.Add(Label("En-tête ↔ corps (mm) :"));
            var headerGap = new SpinnerField(_item.HeaderGapMm, -30, 30, 1,
                "Décalage de l'en-tête depuis le centre de la marge\n"
                + "(positif = vers le bord de page, négatif = vers le corps)");
            headerGap.VerticalAlignment = VerticalAlignment.Center;
            headerGap.ValueChanged += delegate(double value)
            {
                _item.HeaderGapMm = value;
                Rebuild(); // la maquette reflète l'écart
                RaiseChanged();
            };
            row.Children.Add(headerGap);
            row.Children.Add(Label("   Pied ↔ corps (mm) :"));
            var footerGap = new SpinnerField(_item.FooterGapMm, -30, 30, 1,
                "Décalage du pied de page depuis le centre de la marge\n"
                + "(positif = vers le bord de page, négatif = vers le corps)");
            footerGap.VerticalAlignment = VerticalAlignment.Center;
            footerGap.ValueChanged += delegate(double value)
            {
                _item.FooterGapMm = value;
                Rebuild(); // la maquette reflète l'écart
                RaiseChanged();
            };
            row.Children.Add(footerGap);
            row.Children.Add(RibbonRule());

            // Le miroir (28/12) : un livre porte presque toujours le même décor
            // des deux côtés, retourné — une zone se recopie au lieu de se retaper.
            var toVerso = Buttons.Text("Recto → verso", "Recopier l'en-tête et le pied du recto sur le verso, EN MIROIR : ce qui est à droite passe à gauche", Buttons.Compact, Buttons.Look.Outline);
            toVerso.Tag = "template-mirror-to-verso";
            toVerso.VerticalAlignment = VerticalAlignment.Center;
            toVerso.Focusable = false;
            toVerso.IsEnabled = !_preview;
            toVerso.Click += delegate { MirrorSide(true); };
            row.Children.Add(toVerso);
            var toRecto = Buttons.Text("Verso → recto", "Recopier l'en-tête et le pied du verso sur le recto, EN MIROIR : ce qui est à gauche passe à droite", Buttons.Compact, Buttons.Look.Outline);
            toRecto.Tag = "template-mirror-to-recto";
            toRecto.Margin = new Thickness(4, 0, 0, 0);
            toRecto.VerticalAlignment = VerticalAlignment.Center;
            toRecto.Focusable = false;
            toRecto.IsEnabled = !_preview;
            toRecto.Click += delegate { MirrorSide(false); };
            row.Children.Add(toRecto);
            return row;
        }

        /// <summary>« Pages » : où l'en-tête et le pied se taisent — sur la première
        /// page de l'écrit, et sur ses pages VIDES (29/12, Rémi).</summary>
        private Control BuildPagesTab()
        {
            var row = RibbonRow();
            row.Children.Add(Label("Première page :"));
            row.Children.Add(HideBox("Sans en-tête", "template-hide-header", _item.HeaderHideFirst,
                "Ne pas afficher l'en-tête sur la première page du document "
                + "(évite le titre de chapitre en corps ET en haut de page) — « Aperçu » le montre",
                delegate(bool on) { _item.HeaderHideFirst = on; }));
            row.Children.Add(HideBox("Sans pied", "template-hide-footer", _item.FooterHideFirst,
                "Ne pas afficher le pied de page sur la première page du document — « Aperçu » le montre",
                delegate(bool on) { _item.FooterHideFirst = on; }));
            row.Children.Add(RibbonRule());
            row.Children.Add(Label("Pages vides :"));
            row.Children.Add(HideBox("Sans en-tête", "template-empty-header", _item.HeaderHideEmpty,
                "Ne pas afficher l'en-tête sur une page vide : une page sans texte. "
                + "Des lignes vides, des espaces ou un saut de page ne comptent pas pour du texte ; une image ou une note, si.",
                delegate(bool on) { _item.HeaderHideEmpty = on; }));
            row.Children.Add(HideBox("Sans folio", "template-empty-footer", _item.FooterHideEmpty,
                "Ne pas afficher le pied de page — le folio — sur une page vide : une page sans texte. "
                + "Des lignes vides, des espaces ou un saut de page ne comptent pas pour du texte ; une image ou une note, si. "
                + "La page compte toujours dans la numérotation.",
                delegate(bool on) { _item.FooterHideEmpty = on; }));
            return row;
        }

        private CheckBox HideBox(string label, string tag, bool value, string tip, Action<bool> write)
        {
            var box = new CheckBox
            {
                Content = label,
                Foreground = Chrome.Ink,
                Margin = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsChecked = value,
                Tag = tag,
                [ToolTip.TipProperty] = tip
            };
            box.Click += delegate
            {
                write(box.IsChecked == true);
                if (_preview) Rebuild();
                RaiseChanged();
            };
            return box;
        }

        // ------------------------------------------------------------ format bar

        /// <summary>« Texte » : la mise en forme de la zone focalisée.
        /// Sur Avalonia la zone est un TextBox (pas de texte riche) : les
        /// attributs valent pour toute la zone — gras, italique, souligné,
        /// taille, police, alignement vivent dans le run unique du
        /// HeaderFooter, comme le rendu les lit.</summary>
        private Control BuildTextTab()
        {
            var bar = RibbonRow();
            bar.Children.Add(FormatButton("text-b-bold", "Gras",
                delegate { ApplyZone(delegate(TextRun run) { run.Bold = run.Bold == true ? (bool?)null : true; }); }));
            bar.Children.Add(FormatButton("text-italic-bold", "Italique",
                delegate { ApplyZone(delegate(TextRun run) { run.Italic = run.Italic == true ? (bool?)null : true; }); }));
            bar.Children.Add(FormatButton("text-underline-bold", "Souligné",
                delegate { ApplyZone(delegate(TextRun run) { run.Underline = run.Underline == true ? (bool?)null : true; }); }));
            bar.Children.Add(RibbonRule());

            _sizeCombo = new ComboBox
            {
                Width = 52,
                VerticalAlignment = VerticalAlignment.Center,
                IsEditable = true,
                Classes = { "wide-list" }, // la liste déborde du champ étroit (31/10)
                [ToolTip.TipProperty] = "Taille (pt) — tapez une valeur libre puis Entrée"
            };
            foreach (var pt in new[] { 7, 8, 9, 10, 11, 12, 14, 16 }) _sizeCombo.Items.Add(pt);
            _sizeCombo.SelectionChanged += delegate
            {
                if (_syncingBar || _focusedZone == null || _sizeCombo.SelectedItem == null) return;
                var chosen = (int)_sizeCombo.SelectedItem * 4.0 / 3.0;
                ApplyZone(delegate(TextRun run) { run.FontSize = chosen; });
            };
            _sizeCombo.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (_focusedZone == null) return;
                double pt;
                if (!double.TryParse((_sizeCombo.Text ?? "").Trim().Replace(',', '.'),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out pt)) return;
                pt = Math.Max(4, Math.Min(96, pt));
                var chosen = pt * 4.0 / 3.0;
                ApplyZone(delegate(TextRun run) { run.FontSize = chosen; });
            };
            bar.Children.Add(_sizeCombo);

            // Vrai sélecteur de polices système (comme le ruban de l'éditeur).
            _fontCombo = new FontPicker
            {
                Width = 150,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                [ToolTip.TipProperty] = "Police de la zone — tapez un nom puis Entrée, ou parcourez aux flèches"
            };
            _fontCombo.FontChosen += delegate(string name, bool preview)
            {
                if (_syncingBar || _focusedZone == null || string.IsNullOrEmpty(name)) return;
                ApplyZone(delegate(TextRun run) { run.FontFamily = name; });
                if (!preview && _focusedZone != null) _focusedZone.Focus();
            };
            bar.Children.Add(_fontCombo);
            bar.Children.Add(RibbonRule());

            bar.Children.Add(FormatButton("text-align-left-bold", "Aligné à gauche",
                delegate { ApplyAlign("left"); }));
            bar.Children.Add(FormatButton("text-align-center-bold", "Centré",
                delegate { ApplyAlign("center"); }));
            bar.Children.Add(FormatButton("text-align-right-bold", "Aligné à droite",
                delegate { ApplyAlign("right"); }));
            if (!_preview) bar.Children.Add(RibbonHint("Cliquez une zone en haut ou en bas d'une page, puis réglez son allure ici."));
            return bar;
        }

        private void MirrorSide(bool fromRecto)
        {
            if (_item == null) return;
            CommitZones();
            if (fromRecto)
            {
                _item.HeaderVerso = GabaritFile.Mirror(_item.HeaderRecto);
                _item.FooterVerso = GabaritFile.Mirror(_item.FooterRecto);
            }
            else
            {
                _item.HeaderRecto = GabaritFile.Mirror(_item.HeaderVerso);
                _item.FooterRecto = GabaritFile.Mirror(_item.FooterVerso);
            }
            _zones.Clear(); // les zones portent encore le texte d'avant : rien à rapporter
            Rebuild();
            RaiseChanged();
        }

        internal void MirrorForProbe(bool fromRecto) { MirrorSide(fromRecto); }

        /// <summary>Les variables (28/12) : une puce par variable, qui la pose au
        /// curseur de la zone où l'on écrit — au lieu d'une liste à dérouler
        /// et d'un dépliant à lire.</summary>
        private Control BuildVariablesTab()
        {
            var row = RibbonRow();
            row.Children.Add(Label("Poser au curseur :"));
            var variables = new[]
            {
                new[] { "{page}", "Le numéro de la page dans le livre" },
                new[] { "{pages}", "Le nombre total de pages" },
                new[] { "{titre}", "Le titre de l'écrit auquel le gabarit est appliqué" },
                new[] { "{livre}", "Le titre du livre" }
            };
            foreach (var entry in variables)
            {
                var variable = entry[0];
                var chip = new Button
                {
                    Content = variable,
                    FontSize = 12,
                    Height = 22,
                    Padding = new Thickness(8, 0, 8, 0),
                    Margin = new Thickness(2, 0, 2, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = !_preview,
                    Focusable = false, // le clavier reste dans la zone
                    Tag = "template-variable-" + variable.Trim('{', '}'),
                    [ToolTip.TipProperty] = entry[1] + " — cliquez pour la poser au curseur de la zone"
                };
                chip.Click += delegate { InsertVariable(variable); };
                row.Children.Add(chip);
            }
            row.Children.Add(RibbonHint("Cliquez une zone en haut ou en bas d'une page pour l'écrire. Le texte du milieu est un faux texte, aux styles du livre."));
            return row;
        }

        private void InsertVariable(string variable)
        {
            var zone = _focusedZone;
            if (zone == null && _zones.Count > 0) { zone = _zones[_zones.Count - 1]; zone.Focus(); } // rien de choisi : le pied du recto, la place du folio
            if (zone == null) return;
            var text = zone.Text ?? "";
            var at = Math.Max(0, Math.Min(text.Length, zone.CaretIndex));
            zone.Text = text.Insert(at, variable);
            zone.CaretIndex = at + variable.Length;
            ScheduleCommit(zone);
        }

        private Button FormatButton(string icon, string tooltip, Action action)
        {
            var button = new Button
            {
                Content = Icons.Make(icon, 13, Chrome.Ink),
                [ToolTip.TipProperty] = tooltip,
                Width = 30,
                Padding = new Thickness(2),
                Margin = new Thickness(0, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Focusable = false // le focus reste dans la zone
            };
            button.Click += delegate { action(); };
            return button;
        }

        /// <summary>Un attribut du run de la zone focalisée : posé dans le
        /// modèle, reflété sur le TextBox, signalé.</summary>
        private void ApplyZone(Action<TextRun> change)
        {
            var zone = _focusedZone;
            if (zone == null || _item == null || zone.Tag == null) return;
            var tag = (string[])zone.Tag;
            var recto = tag[0] == "r";
            var isHeader = tag[1] == "h";
            var existing = ZoneOf(recto, isHeader);
            var paragraph = ZoneParagraph(existing, zone.Text ?? "");
            change(paragraph.Runs[0]);
            var hf = existing ?? new HeaderFooter();
            hf.Rich = paragraph;
            SetZone(recto, isHeader, hf);
            ApplyZoneLook(zone, paragraph);
            PlaceZone(zone, recto, isHeader);
            SyncFormatBar();
            RaiseChanged();
        }

        private void ApplyAlign(string alignment)
        {
            var zone = _focusedZone;
            if (zone == null || _item == null || zone.Tag == null) return;
            var tag = (string[])zone.Tag;
            var recto = tag[0] == "r";
            var isHeader = tag[1] == "h";
            var existing = ZoneOf(recto, isHeader);
            var paragraph = ZoneParagraph(existing, zone.Text ?? "");
            paragraph.AlignOverride = alignment;
            var hf = existing ?? new HeaderFooter();
            hf.Rich = paragraph;
            SetZone(recto, isHeader, hf);
            ApplyZoneLook(zone, paragraph);
            RaiseChanged();
        }

        // ------------------------------------------------------------ pages

        /// <summary>Une page à sa vraie taille : le faux texte composé, et — hors
        /// aperçu — ses deux zones par-dessus. index : la page de la
        /// composition (0 première du chapitre, 1 verso, 2 recto).</summary>
        private Control BuildPage(PageSetup setup, Composition composition, int index, string caption, double gapAfter)
        {
            var recto = index != 1;
            var width = setup.PageWidthPx;
            var height = setup.PageHeightMm * PageSetup.PxPerMm;
            var grid = new Grid { Width = width, Height = height };
            grid.Children.Add(new SamplePage(composition, index));
            if (!_preview)
            {
                var top = setup.MarginTopMm * PageSetup.PxPerMm;
                var bottom = setup.MarginBottomMm * PageSetup.PxPerMm;
                var inner = setup.MarginLeftMm * PageSetup.PxPerMm;
                var outer = setup.MarginRightMm * PageSetup.PxPerMm;
                var left = recto ? inner : outer;
                var right = recto ? outer : inner;
                grid.Children.Add(BuildZone(recto, true, top, left, right));
                grid.Children.Add(BuildZone(recto, false, bottom, left, right));
            }
            var column = new StackPanel { Margin = new Thickness(0, 0, gapAfter, 0) };
            var label = new TextBlock
            {
                Text = caption,
                Foreground = Chrome.SoftText,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            _captions.Add(label);
            column.Children.Add(label);
            column.Children.Add(new Border
            {
                Background = Chrome.PaperBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                Child = grid,
                Tag = "template-page-" + index
            });
            return column;
        }

        /// <summary>Le faux texte d'une page, dessiné comme l'éditeur dessine un écrit.</summary>
        private sealed class SamplePage : Control
        {
            private readonly Composition _composition;
            private readonly int _index;

            public SamplePage(Composition composition, int index)
            {
                _composition = composition;
                _index = index;
                IsHitTestVisible = false;
            }

            public override void Render(DrawingContext context)
            {
                base.Render(context);
                if (_composition == null || _index >= _composition.Pages.Count) return;
                // Un texte réduit lissé en sous-pixels (ClearType) se borde de couleurs : niveaux de gris ici.
                using (context.PushRenderOptions(new RenderOptions { TextRenderingMode = TextRenderingMode.Antialias }))
                using (context.PushClip(new Rect(Bounds.Size)))
                    ComposedRenderer.DrawPage(context, _composition, _index, true);
            }
        }

        private double ZoneHeight(bool recto, bool isHeader)
        {
            var paragraph = ZoneParagraph(ZoneOf(recto, isHeader), null);
            var size = paragraph.Runs[0].FontSize;
            var px = size.HasValue && size.Value > 0 ? size.Value : 13.3;
            return Math.Max(24, Math.Ceiling(px * 1.4) + 8);
        }

        /// <summary>La zone là où le rendu posera son texte : à l'écart réglé du
        /// bloc de texte (négatif = dans le bloc), 0 = centrée dans la marge
        /// — la même règle que ComposedRenderer.DrawDecor.</summary>
        private void PlaceZone(TextBox zone, bool recto, bool isHeader)
        {
            var setup = BookSetup();
            var marginPx = (isHeader ? setup.MarginTopMm : setup.MarginBottomMm) * PageSetup.PxPerMm;
            var inner = setup.MarginLeftMm * PageSetup.PxPerMm;
            var outer = setup.MarginRightMm * PageSetup.PxPerMm;
            var left = recto ? inner : outer;
            var right = recto ? outer : inner;
            var zoneH = ZoneHeight(recto, isHeader);
            var gap = (isHeader ? _item.HeaderGapMm : _item.FooterGapMm) * PageSetup.PxPerMm;
            var edgeOffset = Math.Max(1, marginPx / 2 - zoneH / 2 - gap);
            zone.Height = zoneH;
            zone.MinHeight = zoneH;
            zone.Margin = isHeader ? new Thickness(left, edgeOffset, right, 0) : new Thickness(left, 0, right, edgeOffset);
        }

        /// <summary>Une zone à écrire, marquée par les outils de la barre.</summary>
        private Control BuildZone(bool recto, bool isHeader, double marginPx, double left, double right)
        {
            var hf = ZoneOf(recto, isHeader);
            var setup = BookSetup();
            var zone = new TextBox
            {
                VerticalAlignment = isHeader ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                BorderBrush = Chrome.PaperSoftInk,
                BorderThickness = new Thickness(0.6),
                Background = Brushes.Transparent,
                Foreground = Chrome.PaperInk,
                CaretBrush = Chrome.PaperInk,
                Padding = new Thickness(4, 2, 4, 2),
                VerticalContentAlignment = VerticalAlignment.Center,
                FontFamily = FontCatalog.FamilyOf(setup.FooterFont ?? "Times New Roman"),
                FontSize = 13.3, // 10 pt
                IsUndoEnabled = false, // Ctrl+Z est celui du projet (28/12)
                Watermark = isHeader ? "En-tête" : "Pied de page",
                Classes = { "zone" }, // la face du papier au survol comme au clavier (Theme)
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Hidden,
                [ToolTip.TipProperty] = (isHeader ? "En-tête du " : "Pied du ") + (recto ? "recto" : "verso")
                    + " — écrivez ici ; la barre règle son allure, les puces posent les variables",
                Tag = new[] { recto ? "r" : "v", isHeader ? "h" : "f" }
            };
            var paragraph = ZoneParagraph(hf, null);
            zone.Text = paragraph.ToPlainText();
            ApplyZoneLook(zone, paragraph);
            PlaceZone(zone, recto, isHeader);
            zone.GotFocus += delegate { _focusedZone = zone; SyncFormatBar(); };
            zone.LostFocus += delegate { CommitZone(zone); };
            zone.TextChanged += delegate { if (!_loading) ScheduleCommit(zone); };
            zone.AddHandler(KeyDownEvent, delegate(object sender, KeyEventArgs e)
            {
                var undo = Ui.IsAction(e, "undo");
                if (!undo && !Ui.IsAction(e, "redo")) return;
                e.Handled = true;
                CommitZones(); // ce qui vient d'être tapé devient une étape
                var handler = HistoryRequested;
                if (handler != null) handler(undo);
            }, RoutingStrategies.Tunnel);
            _zones.Add(zone);
            return zone;
        }

        internal TextBox ZoneForProbe(bool recto, bool isHeader)
        {
            foreach (var zone in _zones)
            {
                var tag = (string[])zone.Tag;
                if ((tag[0] == "r") == recto && (tag[1] == "h") == isHeader) return zone;
            }
            return null;
        }

        internal FontPicker FontPickerForProbe { get { return _fontCombo; } }
        internal int PageCountForProbe { get { return _spread.Children.Count; } }
        internal void ChooseFontForProbe(string name) { ApplyZone(delegate(TextRun run) { run.FontFamily = name; }); }

        private HeaderFooter ZoneOf(bool recto, bool isHeader)
        {
            if (isHeader) return recto ? _item.HeaderRecto : _item.HeaderVerso;
            return recto ? _item.FooterRecto : _item.FooterVerso;
        }

        private void SetZone(bool recto, bool isHeader, HeaderFooter value)
        {
            if (isHeader) { if (recto) _item.HeaderRecto = value; else _item.HeaderVerso = value; }
            else { if (recto) _item.FooterRecto = value; else _item.FooterVerso = value; }
        }

        // ------------------------------------------------------------ zone ↔ modèle

        /// <summary>Le paragraphe d'une zone : le Rich existant ramené à UN
        /// run (les attributs du premier run valent pour tout), sinon les
        /// champs simples (héritage v6), sinon vide. text : le texte tapé à
        /// poser dedans, null = le texte du modèle.</summary>
        private static TextParagraph ZoneParagraph(HeaderFooter hf, string text)
        {
            var paragraph = new TextParagraph();
            TextRun template = null;
            if (hf != null && hf.Rich != null)
            {
                paragraph.AlignOverride = hf.Rich.AlignOverride;
                if (hf.Rich.Runs.Count > 0) template = hf.Rich.Runs[0];
                if (text == null) text = hf.Rich.ToPlainText();
            }
            else if (hf != null && !hf.IsEmpty)
            {
                paragraph.AlignOverride = hf.Align;
                template = new TextRun
                {
                    Bold = hf.Bold ? (bool?)true : null,
                    Italic = hf.Italic ? (bool?)true : null,
                    FontFamily = hf.FontFamily,
                    FontSize = hf.SizePt * 4.0 / 3.0
                };
                if (text == null) text = hf.Text ?? "";
            }
            paragraph.Runs.Add(new TextRun
            {
                Text = text ?? "",
                Bold = template == null ? null : template.Bold,
                Italic = template == null ? null : template.Italic,
                Underline = template == null ? null : template.Underline,
                FontFamily = template == null ? null : template.FontFamily,
                FontSize = template == null ? null : template.FontSize,
                Color = template == null ? null : template.Color
            });
            return paragraph;
        }

        /// <summary>Le TextBox montre les attributs du run (le souligné n'a pas
        /// d'équivalent sur un TextBox : la barre seule le dit).</summary>
        private void ApplyZoneLook(TextBox zone, TextParagraph paragraph)
        {
            var run = paragraph.Runs.Count > 0 ? paragraph.Runs[0] : new TextRun();
            zone.FontWeight = run.Bold == true ? FontWeight.Bold : FontWeight.Normal;
            zone.FontStyle = run.Italic == true ? FontStyle.Italic : FontStyle.Normal;
            if (!string.IsNullOrEmpty(run.FontFamily)) zone.FontFamily = FontCatalog.FamilyOf(run.FontFamily);
            if (run.FontSize.HasValue && run.FontSize.Value > 0) zone.FontSize = run.FontSize.Value;
            zone.TextAlignment = paragraph.AlignOverride == "center" ? TextAlignment.Center
                : paragraph.AlignOverride == "right" ? TextAlignment.Right : TextAlignment.Left;
        }

        private void CommitZone(TextBox zone)
        {
            if (_item == null || zone == null || zone.Tag == null) return;
            var tag = (string[])zone.Tag;
            var recto = tag[0] == "r";
            var isHeader = tag[1] == "h";
            var existing = ZoneOf(recto, isHeader);
            var text = zone.Text ?? "";
            if (text.Trim().Length == 0)
            {
                if (existing != null) { SetZone(recto, isHeader, null); RaiseChanged(); }
                return;
            }
            var paragraph = ZoneParagraph(existing, text);
            // Ne signaler que les VRAIS changements : la perte de focus commite
            // toujours, et un Changed gratuit reconstruisait la Pile en plein
            // clic (le nœud visé disparaissait sous la souris).
            var before = existing == null ? null
                : Json.Write(GabaritFile.BuildHeaderFooter(existing));
            var hf = existing ?? new HeaderFooter();
            hf.Rich = paragraph;
            SetZone(recto, isHeader, hf);
            var after = Json.Write(GabaritFile.BuildHeaderFooter(hf));
            if (before != after) RaiseChanged();
        }

        /// <summary>La barre reflète la sélection de la zone focalisée —
        /// police et taille toujours renseignées, jamais de combos vides.</summary>
        private void SyncFormatBar()
        {
            if (_sizeCombo == null || _focusedZone == null || _focusedZone.Tag == null) return;
            _syncingBar = true;
            try
            {
                var tag = (string[])_focusedZone.Tag;
                var paragraph = ZoneParagraph(ZoneOf(tag[0] == "r", tag[1] == "h"), null);
                var run = paragraph.Runs[0];
                var px = run.FontSize.HasValue && run.FontSize.Value > 0 ? run.FontSize.Value : 13.3;
                var pt = (int)Math.Round(px * 0.75);
                if (_sizeCombo.Items.Contains(pt)) _sizeCombo.SelectedItem = pt;
                else
                {
                    // Valeur hors liste (taille libre) : affichée en texte.
                    _sizeCombo.SelectedIndex = -1;
                    _sizeCombo.Text = pt.ToString();
                }
                _fontCombo.Select(run.FontFamily ?? BookSetup().FooterFont ?? "Times New Roman");
            }
            finally
            {
                _syncingBar = false;
            }
        }

        private DispatcherTimer _commitTimer;
        private TextBox _pendingZone;

        private void ScheduleCommit(TextBox zone)
        {
            _pendingZone = zone;
            if (_commitTimer == null)
            {
                _commitTimer = new DispatcherTimer
                { Interval = TimeSpan.FromMilliseconds(600) };
                _commitTimer.Tick += delegate
                {
                    _commitTimer.Stop();
                    if (_pendingZone != null && _zones.Contains(_pendingZone)) CommitZone(_pendingZone);
                };
            }
            _commitTimer.Stop();
            _commitTimer.Start();
        }

        private void StopCommitTimer()
        {
            if (_commitTimer != null) _commitTimer.Stop();
            _pendingZone = null;
        }

        private TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>Le gabarit a changé : l'historique reçoit l'état d'avant et
        /// celui d'après (un Ctrl+Z le rendra), puis la coquille est prévenue.</summary>
        private void RaiseChanged()
        {
            if (_loading || _item == null) return;
            var now = GabaritFile.Capture(_item);
            if (_baseline != null && now != _baseline)
            {
                var edited = Edited;
                if (edited != null) edited(_item, _baseline, now);
            }
            _baseline = now;
            var handler = Changed;
            if (handler != null) handler();
        }
    }
}
