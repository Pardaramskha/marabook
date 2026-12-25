using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;
using Marabook.Model;
using Profiles = Marabook.Settings.Profiles;

namespace Marabook.App
{
    /// <summary>EditorView, partie « ruban » (segmentation b43) : la barre
    /// de format et ses onglets Texte/Gabarit/Composition/Mise en page,
    /// l'axe d'affichage, les fabriques de boutons et les menus de
    /// palette — rien que la construction et la synchronisation du ruban.</summary>
    public partial class EditorView
    {
        // ============================================================= construction

        private void BuildFormatBar()
        {
            var bar = new Border
            {
                [!Border.BackgroundProperty] = Skin.BarBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            SetDock(bar, Dock.Top);
            // LE RUBAN À DEUX LIGNES (batch 28) : chaque onglet dispose de
            // deux rangées — les blocs denses s'empilent, les séparateurs
            // verticaux courent sur toute la hauteur.
            var panel = TabPanel();
            // SECTION 1 (0.50.0) : le style de paragraphe et l'éditeur de styles,
            // seuls, tout à gauche — le combo en haut, la gestion en bas.
            var styleRows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var styleTop = RibbonRow();
            var styleBottom = RibbonRow();
            styleRows.Children.Add(styleTop);
            styleRows.Children.Add(styleBottom);
            // SECTION 2 : police, taille, variantes en haut ; gras, italique,
            // souligné, barré, un trait, petites majuscules et caractères
            // spéciaux en bas.
            var typeRows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var typeTop = RibbonRow();
            var typeBottom = RibbonRow();
            typeRows.Children.Add(typeTop);
            typeRows.Children.Add(typeBottom);

            _styleCombo = new ComboBox { Width = 150, Margin = new Thickness(0, 0, 2, 0) };
            _styleCombo.SelectionChanged += OnStyleComboChanged;
            // Réappliquer le style courant (« Corps + » → « Corps ») : la liste
            // se referme sur le même item, SelectionChanged ne dit rien.
            _styleCombo.DropDownClosed += delegate
            {
                if (_syncing || _item == null || !ComposedActive) return;
                var chosen = _styleCombo.SelectedItem as ComboBoxItem;
                if (chosen == null || !_composed.CaretHasOverrides()) return;
                var paragraph = _composed.CaretParagraph;
                if (paragraph != null && paragraph.StyleId == (string)chosen.Tag)
                {
                    _composed.ApplyStyle((string)chosen.Tag);
                    _composed.FocusSurface();
                }
            };
            styleTop.Children.Add(_styleCombo);

            var manageStyles = new Button
            {
                Content = new TextBlock { Text = "Aa  Gestion des styles…", FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, // des points de suspension quand la police du skin le fait déborder (26/11)
                [ToolTip.TipProperty] = "Gestion des styles…",
                Width = 150,
                Height = 26,
                Padding = new Thickness(6, 0, 6, 0),
                Margin = new Thickness(0, 0, 2, 0),
                Focusable = false,
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            manageStyles.Click += delegate
            {
                var handler = StylesRequested;
                if (handler != null) handler();
            };
            styleBottom.Children.Add(manageStyles);
            panel.Children.Add(styleRows);
            panel.Children.Add(VerticalRuleTall());

            // Le sélecteur de police partagé (0.50.0) : récentes, trait,
            // alphabet, aperçu « Marabook » ; la frappe n'applique qu'à
            // Entrée, les flèches font défiler les polices en aperçu vivant.
            _fontCombo = new FontPicker
            {
                Width = 150,
                Margin = new Thickness(0, 0, 6, 0),
                [ToolTip.TipProperty] = "Police"};
            _fontCombo.FontChosen += OnFontChosen;
            typeTop.Children.Add(_fontCombo);

            // Sizes are displayed in points (like every word processor);
            // internally everything stays WPF pixels (1 pt = 4/3 px). Même
            // discipline que la police (0.50.0) : la frappe n'applique qu'à
            // Entrée — l'autocomplétion appliquait « 1 » → 10 pt et rendait le
            // clavier au texte, le reste de la frappe partait dedans.
            _sizeCombo = new ComboBox
            {
                Width = 52,
                Margin = new Thickness(0, 0, 10, 0),
                IsEditable = true,
                Classes = { "wide-list" }, // la liste déborde du champ étroit (31/10)
                [ToolTip.TipProperty] = "Taille"};
            foreach (var size in new[] { 8, 9, 10, 11, 12, 13, 14, 16, 18, 20, 22, 24, 28, 32, 36, 48, 72 })
                _sizeCombo.Items.Add(size);
            _sizeCombo.SelectionChanged += OnSizeComboChanged;
            _sizeCombo.DropDownClosed += delegate
            {
                if (_syncing || _sizeCombo.SelectedItem == null || !_sizeDropDownChoice) return;
                _sizeDropDownChoice = false;
                ApplyTypedSize(_sizeCombo.SelectedItem.ToString());
            };
            _sizeCombo.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter || e.Key == Key.Return)
                {
                    e.Handled = true;
                    if (_sizeCombo.IsDropDownOpen) _sizeCombo.IsDropDownOpen = false;
                    ApplyTypedSize(_sizeCombo.Text);
                }
                else if ((e.Key == Key.Up || e.Key == Key.Down) && !_sizeCombo.IsDropDownOpen)
                    _sizeArrowNav = true;
            };
            typeTop.Children.Add(_sizeCombo);

            // Variantes de caractère (Fin, Normal, Moyen, Demi-gras, Gras, Noir).
            var weightBtn = new Button
            {
                [ToolTip.TipProperty] = "Variantes de caractère",
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false,
                Content = Icons.Make("font-variant", 14, Chrome.Ink)
            };
            var weightMenu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = weightBtn };
            weightBtn.ContextMenu = weightMenu;
            weightBtn.Click += delegate
            {
                BuildWeightMenu(weightMenu); // graisses de LA police, coche incluse
                Ui.ShowMenu(weightMenu, weightBtn);
            };
            typeTop.Children.Add(weightBtn);

            _boldBtn = FormatToggle("G", "Gras", true, false, false, false);
            _boldBtn.Click += delegate
            {
                if (ComposedActive) { _composed.ToggleBold(); _composed.FocusSurface(); }
            };
            _italicBtn = FormatToggle("I", "Italique", false, true, false, false);
            _italicBtn.Click += delegate
            {
                if (ComposedActive) { _composed.ToggleItalic(); _composed.FocusSurface(); }
            };
            _underBtn = FormatToggle("S", "Souligné", false, false, true, false);
            _underBtn.Click += delegate
            {
                if (ComposedActive) { _composed.ToggleUnderline(); _composed.FocusSurface(); }
            };
            _strikeBtn = FormatToggle("B", "Barré", false, false, false, true);
            _strikeBtn.Click += delegate
            {
                if (ComposedActive) { _composed.ToggleStrike(); _composed.FocusSurface(); }
            };
            // Icônes Flaticon (batch 28) — les lettres G/I/S/B laissent place
            // aux glyphes universels.
            DressToggle(_boldBtn, "bold", 12);
            DressToggle(_italicBtn, "italic", 12);
            DressToggle(_underBtn, "underline", 12);
            DressToggle(_strikeBtn, "strikethrough", 12);
            typeBottom.Children.Add(_boldBtn);
            typeBottom.Children.Add(_italicBtn);
            typeBottom.Children.Add(_underBtn);
            typeBottom.Children.Add(_strikeBtn);
            // Un trait de la hauteur des boutons, puis les deux nouveaux
            // carrés (0.50.0) : petites majuscules (bascule) et le tiroir des
            // caractères spéciaux.
            typeBottom.Children.Add(VerticalRule());
            _smallCapsBtn = new ToggleButton
            {
                Classes = { Marabook.App.Theme.Owned },
                [ToolTip.TipProperty] = "Petites majuscules",
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false
            };
            DressToggle(_smallCapsBtn, "smallcaps", 14);
            _smallCapsBtn.Click += delegate
            {
                if (ComposedActive) { _composed.ToggleSmallCaps(); _composed.FocusSurface(); }
            };
            typeBottom.Children.Add(_smallCapsBtn);
            var specialBtn = new Button
            {
                [ToolTip.TipProperty] = "Caractères spéciaux",
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false,
                Content = Icons.Make("special-chars", 14, Chrome.Ink)
            };
            _specialDrawer = SpecialCharsDrawer.Build(specialBtn,
                delegate
                {
                    var name = _composed != null && _item != null && ComposedActive ? _composed.GetCaretFontFamily() : null;
                    return name == null ? null : FontCatalog.FamilyOf(name);
                },
                delegate(string text)
                {
                    if (!ComposedActive || _item == null) return;
                    _composed.InsertSpecial(text);
                    _composed.FocusSurface();
                });
            // Le clic sur le bouton pendant que le tiroir est ouvert : la fermeture
            // automatique (clic hors du tiroir) l'a déjà refermé au moment où Click
            // arrive — sans garde, il se rouvrait aussitôt (1/11).
            var drawerClosedAt = DateTime.MinValue;
            _specialDrawer.Closed += delegate { drawerClosedAt = DateTime.UtcNow; };
            specialBtn.Click += delegate
            {
                if (_specialDrawer.IsOpen) { _specialDrawer.IsOpen = false; return; }
                if ((DateTime.UtcNow - drawerClosedAt).TotalMilliseconds < 300) return;
                SpecialCharsDrawer.Open(_specialDrawer); // le contenu rebâti avant l'ouverture (1/11)
            };
            _specialButtonForProbe = specialBtn;
            typeBottom.Children.Add(specialBtn);
            panel.Children.Add(typeRows);
            panel.Children.Add(VerticalRuleTall());

            // Bloc alignements (haut) / listes (bas), borne a droite.
            var alignRows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var alignTop = RibbonRow();
            var alignBottom = RibbonRow();
            alignRows.Children.Add(alignTop);
            alignRows.Children.Add(alignBottom);

            _alignLeft = AlignToggle("left", "Aligné à gauche");
            _alignCenter = AlignToggle("center", "Centré");
            _alignRight = AlignToggle("right", "Aligné à droite");
            _alignJustify = AlignToggle("justify", "Justifié");
            _alignLeft.Content = Icons.Make("align-left", 12, Chrome.Ink);
            _alignCenter.Content = Icons.Make("align-center", 12, Chrome.Ink);
            // Pas d'icône « droite » dans le jeu : la gauche, en miroir.
            var alignRightIcon = Icons.Make("align-left", 12, Chrome.Ink) as Control;
            if (alignRightIcon != null)
                alignRightIcon.RenderTransform = new ScaleTransform(-1, 1);
            _alignRight.Content = alignRightIcon;
            _alignJustify.Content = Icons.Make("align-justify", 12, Chrome.Ink);
            alignTop.Children.Add(_alignLeft);
            alignTop.Children.Add(_alignCenter);
            alignTop.Children.Add(_alignRight);
            alignTop.Children.Add(_alignJustify);
            // L'interligne du document (22/09) : un multiplicateur de la
            // valeur d'interligne des styles — 1, 1,25, 1,5, 1,75, 2.
            var leadingIcon = Icons.Make("interligne", 14, Chrome.SoftText) as Control;
            if (leadingIcon != null)
            {
                ToolTip.SetTip(leadingIcon, "Interligne");
                leadingIcon.VerticalAlignment = VerticalAlignment.Center;
                leadingIcon.Margin = new Thickness(6, 0, 3, 0);
                alignTop.Children.Add(leadingIcon);
            }
            _leadingCombo = new ComboBox
            {
                Width = 58,
                Height = Buttons.Compact,
                VerticalAlignment = VerticalAlignment.Center,
                Focusable = false,
                [ToolTip.TipProperty] = "Interligne"
            };
            foreach (var factor in LeadingFactors)
                _leadingCombo.Items.Add(new ComboBoxItem { Content = factor.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")), Tag = factor });
            _leadingCombo.SelectedIndex = 0;
            _leadingCombo.SelectionChanged += delegate
            {
                if (_syncingPage || _item == null || _item.Document == null) return;
                var chosen = _leadingCombo.SelectedItem as ComboBoxItem;
                if (chosen == null) return;
                var value = (double)chosen.Tag;
                if (Math.Abs(_item.Document.LineSpacing - value) < 0.001) return;
                _item.Document.LineSpacing = value;
                if (ComposedActive) _composed.RefreshComposition();
                var handler = DocumentSettingChanged;
                if (handler != null) handler();
            };
            alignTop.Children.Add(_leadingCombo);

            _bulletBtn = IconToggle("list-bullets", "Liste à puces");
            _bulletBtn.Click += delegate
            {
                if (ComposedActive) { _composed.ApplyList("bullet"); _composed.FocusSurface(); }
            };
            _numberBtn = IconToggle("list-numbers-bold", "Liste numérotée");
            _numberBtn.Click += delegate
            {
                if (ComposedActive) { _composed.ApplyList("number"); _composed.FocusSurface(); }
            };
            _checkBtn = IconToggle("list-check", "Case à cocher");
            _checkBtn.Click += delegate
            {
                if (ComposedActive) _composed.TypeText("☐ ");
            };
            alignBottom.Children.Add(_bulletBtn);
            alignBottom.Children.Add(_numberBtn);
            alignBottom.Children.Add(_checkBtn);
            // Décalage du paragraphe (17/09), façon Word : + pousse le bloc de
            // 0,5 cm, − ramène tout à la marge (alinéa du style et retrait de
            // liste compris ; une seconde fois : le style reprend la main).
            var indentAdd = IconButton("space-add", "Ajouter un décalage");
            indentAdd.Margin = new Thickness(7, 0, 1, 0);
            indentAdd.Click += delegate
            {
                if (ComposedActive) { _composed.ApplyIndent(true); _composed.FocusSurface(); }
            };
            var indentRemove = IconButton("space-remove", "Retirer le décalage");
            indentRemove.Click += delegate
            {
                if (ComposedActive) { _composed.ApplyIndent(false); _composed.FocusSurface(); }
            };
            alignBottom.Children.Add(indentAdd);
            alignBottom.Children.Add(indentRemove);
            panel.Children.Add(alignRows);
            panel.Children.Add(VerticalRuleTall());

            // Bloc couleurs (haut) / insertions (bas) — deux rangées (b43).
            var restRows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var restTop = RibbonRow();
            var restBottom = RibbonRow();
            restRows.Children.Add(restTop);
            restRows.Children.Add(restBottom);
            panel.Children.Add(restRows);

            restTop.Children.Add(PaletteButton("Couleur du texte", true));
            restTop.Children.Add(PaletteButton("Surlignage", false));
            // L'insertion d'image a son onglet « Image » (0.50.0), en grand carré.

            var ruleBtn = new Button
            {
                [ToolTip.TipProperty] = "Ligne horizontale",
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false,
                Content = Icons.Make("horizontal-rule", 14, Chrome.Ink)
            };
            ruleBtn.Click += delegate { InsertRule(); };
            restBottom.Children.Add(ruleBtn);

            var separatorBtn = new Button
            {
                [ToolTip.TipProperty] = "Séparateur de scène",
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false,
                Content = Icons.Make("scene-ellipsis", 14, Chrome.Ink)
            };
            separatorBtn.Click += delegate { InsertSeparator(); };
            restBottom.Children.Add(separatorBtn);
            // Le point médian (22/09) : un bouton à côté du séparateur, et le
            // raccourci « :: » de la typographie à la frappe.
            var middleDotBtn = new Button
            {
                [ToolTip.TipProperty] = "Point médian (raccourci : « :: »)",
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false,
                Content = Icons.Make("point-median", 14, Chrome.Ink)
            };
            middleDotBtn.Click += delegate
            {
                if (ComposedActive) { _composed.TypeText("·"); _composed.FocusSurface(); }
            };
            restBottom.Children.Add(middleDotBtn);

            panel.Children.Add(VerticalRuleTall());
            // Les caractères d'impression : un grand carré (13/09), puis
            // l'approche dans sa propre section, centrée verticalement.
            _marksBtn = BigSquareToggle("paragraph", "Caractères d'impression", null);
            _marksBtn.Click += delegate
            {
                var handler = MarksToggled;
                if (handler != null) handler(_marksBtn.IsChecked == true);
            };
            panel.Children.Add(_marksBtn);
            // L'approche vit dans Formatage depuis le 29/10 (Rémi), avec les
            // lignes lâches — BuildTrackingPanel, appelé par BuildFormatTab.
            FinishRibbon(bar, panel);
        }

        /// <summary>L'approche (tracking, millièmes de cadratin) — champ de
        /// valeur à la Adobe : petits boutons ± verticaux à gauche, valeur
        /// absolue lisible et retouchable. Rendue par le compositeur
        /// (Prépresse, aperçu, PDF). Plus de libellé « Approche » (b43) :
        /// l'icône et son infobulle suffisent. Dans Formatage (29/10, Rémi),
        /// masquable par le profil (« Options d'espacement »).</summary>
        private StackPanel BuildTrackingPanel()
        {
            var rest = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var kerningIcon = Icons.Make("kerning", 13, Chrome.SoftText) as Control;
            if (kerningIcon != null)
            {
                kerningIcon.VerticalAlignment = VerticalAlignment.Center;
                kerningIcon.Margin = new Thickness(2, 0, 4, 0);
                ToolTip.SetTip(kerningIcon, "Approche");
                rest.Children.Add(kerningIcon);
            }
            var spinner = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var trackUp = new RepeatButton
            {
                Content = "▲",
                FontSize = 6,
                Width = 15,
                Height = 11,
                Padding = new Thickness(0, -1, 0, 0),
                Focusable = false,
                [ToolTip.TipProperty] = "+5"
            };
            trackUp.Click += delegate { ApplyTrackingStep(5); };
            var trackDown = new RepeatButton
            {
                Content = "▼",
                FontSize = 6,
                Width = 15,
                Height = 11,
                Padding = new Thickness(0, -1, 0, 0),
                Focusable = false,
                [ToolTip.TipProperty] = "−5"
            };
            trackDown.Click += delegate { ApplyTrackingStep(-5); };
            spinner.Children.Add(trackUp);
            spinner.Children.Add(trackDown);
            rest.Children.Add(spinner);
            _trackingBox = new TextBox
            {
                Width = 42,
                Margin = new Thickness(1, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Text = "0",
                [ToolTip.TipProperty] = "Approche"
            };
            _trackingBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                double value;
                if (double.TryParse((_trackingBox.Text ?? "").Trim().Replace(',', '.'),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out value))
                    ApplyTrackingAbsolute(value);
            };
            rest.Children.Add(_trackingBox);
            return rest;
        }

        private RibbonStrip _ribbonStrip; // la bande des onglets : menu « … », axe d'affichage en icônes (26/12)
        internal RibbonStrip RibbonStripForProbe { get { return _ribbonStrip; } }

        /// <summary>Le panneau d'outils de l'onglet actif (sonde, et pour montrer un contrôle parti dans le volet).</summary>
        internal RibbonPanel ActiveRibbonPanelForProbe
        {
            get { var tab = _ribbonTabs == null ? null : _ribbonTabs.SelectedItem as TabItem; return tab == null ? null : tab.Content as RibbonPanel; }
        }

        /// <summary>La rangée d'onglets du ruban et l'axe d'affichage, posés
        /// dans la barre.</summary>
        private void FinishRibbon(Border bar, Control panel)
        {
            // Ribbon: « Texte » (this panel) + « Mise en page » (page setup).
            // Gabarit RibbonTabs (17/09) : l'axe d'affichage vit dans la rangée
            // des chips (Tag), le contenu de l'onglet prend toute la largeur —
            // fini la réserve de 236 px qui rognait les sections de droite.
            var tabs = new TabControl
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0)
            };
            tabs.Classes.Add("ribbon");
            tabs.ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel>(delegate { return new RibbonTabRow(); }); // une seule rangée d'onglets (26/12)
            _ribbonTabs = tabs; // l'onglet Image suit la sélection d'une image (0.50.0)
            tabs.Items.Add(new TabItem { Header = "Texte", Content = panel });
            tabs.Items.Add(new TabItem { Header = "Image", Content = BuildImageTab() }); // 0.50.0
            tabs.Items.Add(new TabItem { Header = "Insertion", Content = BuildInsertTab() });
            tabs.Items.Add(new TabItem { Header = "Formatage", Content = BuildFormatTab() });
            tabs.Items.Add(new TabItem { Header = "Mise en page", Content = BuildPageSetupTab() });
            // L'onglet Gabarit a rejoint Prépresse (26/12, Rémi) : ses deux boutons y ont leur section.
            // Prépresse (ex-Composition) ferme la rangée.
            tabs.Items.Add(new TabItem { Header = "Révision", Content = BuildRevisionTab() });
            tabs.Items.Add(new TabItem { Header = "Correction", Content = BuildCorrectionTab() });
            tabs.Items.Add(new TabItem { Header = "Prépresse", Content = BuildCompositionTab() });

            // L'AXE D'AFFICHAGE (batch 26), collé au bord droit des onglets :
            // comment on VOIT la page — Pages (marges, folios, gabarits),
            // Brouillon (colonne continue sans décor), Calme (rien que le
            // texte). Même moteur, même pivot dessous — jamais un moteur.
            var views = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 6, 0)
            };
            // « Plan » (batch 35) : visible quand une colonne d'un plan est
            // reliée à l'écrit — renvoie au plan.
            _planBtn = new Button
            {
                Content = Icons.Label("arrow-up-right-bold", "Plan", 10, Chrome.Ink),
                Padding = new Thickness(8, 1, 8, 1),
                Margin = new Thickness(0, 0, 10, 0),
                FontSize = 11,
                Focusable = false,
                IsVisible = false,
                [ToolTip.TipProperty] = "Plan"
            };
            _planBtn.Click += delegate
            {
                var plan = _item == null || PlanLocator == null ? null : PlanLocator(_item);
                var handler = PlanRequested;
                if (plan != null && handler != null) handler(plan);
            };
            views.Children.Add(_planBtn);
            _pagesViewBtn = ViewToggle("Pages", null);
            _pagesViewBtn.Click += delegate { SetDraftView(false); };
            views.Children.Add(_pagesViewBtn);
            _draftViewBtn = ViewToggle("Brouillon", null);
            _draftViewBtn.Click += delegate { SetDraftView(true); };
            views.Children.Add(_draftViewBtn);
            _calmViewBtn = ViewToggle("Calme", null);
            _calmViewBtn.Click += delegate
            {
                UpdateViewButtons(); // l'état réel suivra SetCalm
                var handler = CalmRequested;
                if (handler != null) handler();
            };
            views.Children.Add(_calmViewBtn);
            UpdateViewButtons();

            tabs.Tag = views; // rendu par le gabarit, à droite des chips
            // Ruban étroit (26/12, ex-17/09) : l'axe d'affichage passe en icônes seules quand les onglets ne tiennent
            // plus à côté de lui — c'est la bande du ruban (RibbonStrip) qui le décide, AVANT d'envoyer un onglet
            // dans son menu « … ».
            tabs.TemplateApplied += delegate(object sender, Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
            {
                _ribbonStrip = e.NameScope.Find<RibbonStrip>("Strip");
                if (_ribbonStrip == null) return;
                _ribbonStrip.CompactChanged += delegate(bool compact)
                {
                    CompactViewToggle(_pagesViewBtn, "files-bold", "Pages", compact);
                    CompactViewToggle(_draftViewBtn, "article-bold", "Brouillon", compact);
                    CompactViewToggle(_calmViewBtn, "book-open-text-bold", "Calme", compact);
                };
            };
            bar.Child = tabs;
            _ribbonBar = bar;
            Children.Add(bar);
        }

        private ToggleButton ViewToggle(string label, string tooltip)
        {
            var button = Buttons.TextToggle(label, tooltip, Buttons.Compact);
            button.Margin = new Thickness(4, 0, 0, 0);
            return button;
        }

        /// <summary>Bascule un bouton de l'axe d'affichage entre son libellé
        /// et une icône seule (ruban étroit) ; l'état d'origine est gardé
        /// dans Tag pour le retour.</summary>
        private static void CompactViewToggle(ToggleButton button, string icon, string label, bool compact)
        {
            if (button == null) return;
            var saved = button.Tag as object[];
            if (compact)
            {
                if (saved == null)
                    button.Tag = saved = new[] { button.Content, ToolTip.GetTip(button), button.Padding };
                button.Content = Icons.Make(icon, 14, Chrome.Ink);
                ToolTip.SetTip(button, label);
                button.Padding = new Thickness(7, 0, 7, 0);
            }
            else if (saved != null)
            {
                button.Content = saved[0];
                ToolTip.SetTip(button, saved[1]);
                button.Padding = (Thickness)saved[2];
                button.Tag = null;
            }
        }

        /// <summary>L'état du sélecteur d'affichage — une seule position
        /// enfoncée.</summary>
        private void UpdateViewButtons()
        {
            if (_pagesViewBtn == null) return;
            _pagesViewBtn.IsChecked = !_calm && !_draftView;
            _draftViewBtn.IsChecked = !_calm && _draftView;
            _calmViewBtn.IsChecked = _calm;
        }

        /// <summary>Bascule Pages ↔ Brouillon : ré-attache la surface composée
        /// avec le réglage de page dérivé. Persistant (réglage d'application).</summary>
        private void SetDraftView(bool draft)
        {
            _draftView = draft;
            Settings.AppSettings.DraftView = draft;
            Settings.AppSettings.Save();
            UpdateViewButtons();
            AttachComposed();
        }

        /// <summary>Le réglage de page du BROUILLON : même moteur, même pivot —
        /// colonne continue à mesure confortable, sans marges apparentes,
        /// numéros de ligne ni folio. Les « pages » gardent le RATIO A4
        /// (1 : √2) quel que soit le format du document (batch 34) — une
        /// tranche de 165 × 233 mm. Ce n'est PAS un troisième chemin de
        /// composition, juste un PageSetup dérivé (doctrine du lot B.2).</summary>
        private static PageSetup DraftSetup(PageSetup source)
        {
            var draft = source.Clone();
            draft.PageWidthMm = 165;
            draft.PageHeightMm = Math.Round(165 * 297.0 / 210.0, 1); // 233,4 : ratio A4
            draft.MarginTopMm = 10;
            draft.MarginBottomMm = 10;
            draft.MarginLeftMm = 18;
            draft.MarginRightMm = 18;
            draft.Columns = 1;
            draft.ShowMarginGuides = false;
            draft.ShowBleed = false;
            draft.LineNumbers = false;
            draft.FooterPageNumbers = false;
            return draft;
        }

        /// <summary>Mode calme : le ruban s'efface, la coquille masque le
        /// reste (Pile, inspecteur, menus, barre d'état).</summary>
        public void SetCalm(bool calm)
        {
            _calm = calm;
            Ui.Post(DispatcherPriority.Background, new Action(delegate { SyncTopFloat(); PlaceAnnotateFloat(); })); // les boutons flottants s'effacent en mode calme (02/12)
            _ribbonBar.IsVisible = calm ? false : true;
            if (calm) _searchBar.IsVisible = false;
            // La feuille du calme (13/09) : A4 nue, ombre réelle, air en tête,
            // pas de marqueurs veuves/orphelines — et retour à l'axe choisi
            // (Pages ou Brouillon) en sortant. Même moteur, réglage dérivé.
            ComposedRenderer.ShowWidowMarks = WidowMarksWanted(); // ni pour un profil qui s'en passe (27/10), ni bouton décoché (29/10)
            _composed.CalmLook = calm;
            AttachComposed();
            UpdateRulers();      // les règles s'effacent en calme
            UpdateViewButtons(); // le sélecteur d'affichage suit
            RebuildCorrectionPanel();
            RebuildAnnotationsPanel();
        }

        /// <summary>Le réglage de page du MODE CALME (13/09) : une feuille A4
        /// à marges régulières, sans guides, numéros de ligne ni folio —
        /// toujours la même, quel que soit le format du document.</summary>
        private static PageSetup CalmSetup(PageSetup source)
        {
            var calm = source.Clone();
            calm.PageWidthMm = 210;
            calm.PageHeightMm = 297;
            calm.MarginTopMm = 22;
            calm.MarginBottomMm = 22;
            calm.MarginLeftMm = 25;
            calm.MarginRightMm = 25;
            calm.Columns = 1;
            calm.ShowMarginGuides = false;
            calm.ShowBleed = false;
            calm.LineNumbers = false;
            calm.FooterPageNumbers = false;
            return calm;
        }

        // ============================================================= « Gabarit » tab

        /// <summary>Onglet « Gabarit » (13/09) : en-tête et pied de page en
        /// deux boutons d'une ligne superposés, même largeur ; la note sur
        /// les gabarits de livre dans sa propre section, repliée.</summary>
        /// <summary>L'en-tête et le pied de page (l'ancien onglet Gabarit, 26/12) : une section de Prépresse,
        /// après l'aperçu, l'impression et l'export. Pour un écrit de livre, elle seule est grisée — le
        /// gabarit du livre gouverne.</summary>
        private Control BuildDecorSection()
        {
            var header = OneLine("sort-descending-bold", "Éditer l'en-tête…", null);
            header.Click += delegate { EditHeaderFooter(true); };
            var footer = OneLine("sort-ascending-bold", "Éditer le pied de page…", null);
            footer.Click += delegate { EditHeaderFooter(false); };
            _decorSection = Stacked(header, footer);
            return _decorSection;
        }

        /// <summary>Approche sur la sélection (le réglage s'applique au pivot
        /// et se voit à l'écran, à l'aperçu et au PDF).</summary>
        private void ApplyTrackingStep(double delta)
        {
            if (_item == null || !ComposedActive) return;
            _composed.ApplyTracking(delta);
            SyncTrackingBox();
            _composed.FocusSurface();
        }

        private void ApplyTrackingAbsolute(double value)
        {
            if (_item == null || !ComposedActive) return;
            _composed.SetTracking(value);
            SyncTrackingBox();
            _composed.FocusSurface();
        }

        /// <summary>Combos et bascules du ruban : style, police, taille et
        /// formats au caret de la surface composée.</summary>
        private void SyncToolbarComposed()
        {
            if (!ComposedActive || _item == null || _styleCombo == null) return;
            _syncing = true;
            try
            {
                string styleId, fontFamily;
                double sizePt;
                _composed.CaretFormat(out styleId, out fontFamily, out sizePt);
                ComboBoxItem match = null;
                foreach (ComboBoxItem candidate in _styleCombo.Items)
                    if ((string)candidate.Tag == styleId) { match = candidate; break; }
                _styleCombo.SelectedItem = match;
                // Le suffixe « + » (22/09) : le paragraphe s'écarte de son style
                // (alignement, décalage, alinéa posés à la main) — resélectionner
                // le style efface ces écarts.
                var overridden = _composed.CaretHasOverrides();
                foreach (ComboBoxItem candidate in _styleCombo.Items)
                {
                    var label = StyleLabelOf(candidate);
                    var style = _styles.Find((string)candidate.Tag);
                    if (label != null && style != null) label.Text = style.Name + (candidate == match && overridden ? " +" : "");
                }
                // L'état de la SÉLECTION à trois valeurs (0.50.0) : une police
                // ou une taille qui se mélangent vident leur combo, une
                // bascule qui se mélange reste décochée mais porte un point
                // jaune en haut à droite (« entre-deux »).
                bool? boldState, italicState, underlineState, strikeState;
                string selectionFont;
                double? selectionSize;
                bool mixedFont, mixedSize;
                _composed.SelectionFormatState(out boldState, out italicState, out underlineState, out strikeState,
                    out selectionFont, out selectionSize, out mixedFont, out mixedSize);
                _lastAppliedFont = null; // le caret a bougé : le prochain choix s'applique
                if (mixedFont) _fontCombo.ShowMixed();
                else _fontCombo.Select(selectionFont ?? fontFamily);
                if (mixedSize)
                {
                    _sizeCombo.SelectedItem = null;
                    _sizeCombo.Text = "";
                }
                else
                {
                    var shownPt = selectionSize ?? sizePt;
                    _sizeCombo.SelectedItem = (int)Math.Round(shownPt);
                    if (_sizeCombo.SelectedItem == null)
                        _sizeCombo.Text = shownPt.ToString("0.#",
                            System.Globalization.CultureInfo.CurrentCulture);
                }

                // Les BASCULES aussi (gras/italique/…, alignements exclusifs,
                // listes) — sans cette synchro, un ToggleButton cliqué gardait
                // son état à lui (centré ET justifié actifs à la fois).
                bool bold, italic, underline, strike;
                string align, listKind;
                _composed.SelectionFlags(out bold, out italic, out underline,
                    out strike, out align, out listKind);
                SetToggleState(_boldBtn, boldState);
                SetToggleState(_italicBtn, italicState);
                SetToggleState(_underBtn, underlineState);
                SetToggleState(_strikeBtn, strikeState);
                if (_smallCapsBtn != null) SetToggleState(_smallCapsBtn, _composed.SmallCapsState());
                _alignLeft.IsChecked = align == "left";
                _alignCenter.IsChecked = align == "center";
                _alignRight.IsChecked = align == "right";
                _alignJustify.IsChecked = align == "justify";
                _bulletBtn.IsChecked = listKind == "bullet";
                _numberBtn.IsChecked = listKind == "number";
            }
            finally
            {
                _syncing = false;
            }
        }

        /// <summary>Reflète l'approche de la sélection dans le champ (vide =
        /// valeurs mixtes).</summary>
        private void SyncTrackingBox()
        {
            if (_trackingBox == null || _trackingBox.IsFocused) return;
            if (!ComposedActive || _item == null) { _trackingBox.Text = "0"; return; }
            var value = _composed.SelectionTracking();
            _trackingBox.Text = value.HasValue
                ? value.Value.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture)
                : "";
        }

        private async void EditHeaderFooter(bool isHeader)
        {
            if (_item == null) return;
            var edited = await HeaderFooterDialog.Edit(Ui.OwnerOf(this),
                isHeader ? _item.Header : _item.Footer, isHeader);
            if (edited == null) return; // annulé
            if (isHeader) _item.Header = edited.IsEmpty ? null : edited;
            else _item.Footer = edited.IsEmpty ? null : edited;
            Decor = PageDecor.For(_item, _project);
            if (ComposedActive)
            {
                _composed.Decor = Decor;
                _composed.RefreshComposition();
            }
            NotifyEdited();
        }

        // ============================================================= « Prépresse » tab (ex-Composition, 29/10)

        public event Action PreviewRequested;  // Aperçu des pages
        public event Action PrintRequested;    // Imprimer / PDF
        public event Action ExportRequested;   // Exporter l'écrit
        public event Action PdfRequested;      // le gestionnaire d'export sur « PDF A4 » (18/11 ; ex-PDF prêt à imprimer, 4b-2)

        /// <summary>Onglet « Composition » (13/09) : l'aperçu en grand carré
        /// dans sa section ; Imprimer et « Exporter en PDF » superposés ;
        /// l'export. Les deux boutons d'export ouvrent le gestionnaire
        /// d'export, l'écrit déjà coché (18/11).</summary>
        private Control BuildCompositionTab()
        {
            var panel = TabPanel();
            var preview = BigSquare("book-open-text-bold", "Aperçu des pages", null);
            preview.Click += delegate { var handler = PreviewRequested; if (handler != null) handler(); };
            panel.Children.Add(preview);
            panel.Children.Add(VerticalRuleTall());
            var print = OneLine("printer-bold", "Imprimer", null);
            print.Click += delegate { var handler = PrintRequested; if (handler != null) handler(); };
            var pdf = OneLine("document-file", "Exporter en PDF…", null);
            pdf.Click += delegate { var handler = PdfRequested; if (handler != null) handler(); };
            panel.Children.Add(Stacked(print, pdf));
            panel.Children.Add(VerticalRuleTall());
            var export = OneLine("file-arrow-down-bold", "Exporter l'écrit…", null);
            export.Click += delegate { var handler = ExportRequested; if (handler != null) handler(); };
            panel.Children.Add(export);
            panel.Children.Add(VerticalRuleTall());
            panel.Children.Add(BuildDecorSection());
            return panel;
        }

        // ============================================================= « Mise en page » tab

        private ComboBox _marginsCombo, _sizeComboPage, _columnsCombo, _gutterCombo;

        internal ComboBox ColumnsComboForProbe { get { return _columnsCombo; } }
        internal ComboBox GutterComboForProbe { get { return _gutterCombo; } }

        /// <summary>Les gouttières offertes au ruban, en mm (lot D, 05/12).</summary>
        private static readonly double[] GutterChoices = { 3, 4, 5, 6, 8, 10, 12 };

        private static string GutterLabel(double mm)
        {
            return mm.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + " mm";
        }

        /// <summary>Cale la liste des gouttières sur la mise en page : une
        /// valeur hors liste (venue d'un fichier) y entre, à sa place.</summary>
        private void SyncGutter(PageSetup page)
        {
            if (_gutterCombo == null) return;
            _gutterCombo.IsEnabled = page.ColumnCount > 1;
            // La valeur est déjà dans la liste (le cas d'un choix fait ici même) : rien
            // n'est rebâti — vider la liste depuis son propre évènement de sélection la casse.
            for (var i = 0; i < _gutterCombo.Items.Count; i++)
            {
                var item = _gutterCombo.Items[i] as ComboBoxItem;
                if (item == null || !(item.Tag is double) || Math.Abs((double)item.Tag - page.ColumnGapMm) >= 0.01) continue;
                if (_gutterCombo.SelectedIndex != i) _gutterCombo.SelectedIndex = i;
                return;
            }
            var values = new List<double>(GutterChoices);
            if (!values.Exists(delegate(double v) { return Math.Abs(v - page.ColumnGapMm) < 0.01; })) values.Add(page.ColumnGapMm);
            values.Sort();
            _gutterCombo.Items.Clear();
            foreach (var value in values) _gutterCombo.Items.Add(new ComboBoxItem { Content = GutterLabel(value), Tag = value });
            for (var i = 0; i < values.Count; i++)
                if (Math.Abs(values[i] - page.ColumnGapMm) < 0.01) _gutterCombo.SelectedIndex = i;
        }
        private ToggleButton _guidesBtn, _bleedBtn, _lineNumbersBtn, _looseBtn, _folioBtn, _baselineBtn, _baselineShowBtn;
        private ComboBox _baselineStepCombo;

        internal ToggleButton BaselineToggleForProbe { get { return _baselineBtn; } }
        internal ToggleButton BleedToggleForProbe { get { return _bleedBtn; } }
        internal ToggleButton BaselineShowToggleForProbe { get { return _baselineShowBtn; } }
        internal ComboBox BaselineStepComboForProbe { get { return _baselineStepCombo; } }

        /// <summary>Les pas de grille offerts au ruban, en points (0 = l'interligne du style Corps).</summary>
        private static readonly double[] BaselineSteps = { 0, 11, 12, 13, 14, 15, 16, 18, 20 };

        private static string BaselineStepLabel(double pt) { return BaselineStepLabel(pt, 0); }

        /// <summary>autoPt : la valeur que prend le pas « auto » pour l'écrit ouvert, montrée entre parenthèses (06/12, Rémi) ; 0 = inconnue.</summary>
        private static string BaselineStepLabel(double pt, double autoPt)
        {
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            if (pt > 0) return pt.ToString("0.#", culture) + " pt";
            return autoPt > 0 ? "Pas : auto (" + autoPt.ToString("0.#", culture) + " pt)" : "Pas : auto";
        }

        /// <summary>Le pas « auto » de l'écrit ouvert, en points ; 0 hors de la vue composée.</summary>
        private double AutoBaselineStepPt()
        {
            return ComposedActive ? Math.Round(_composed.AutoGridStepPx * 72.0 / 96.0, 1) : 0;
        }

        internal string BaselineAutoLabelForProbe
        {
            get
            {
                foreach (var entry in _baselineStepCombo.Items)
                {
                    var item = entry as ComboBoxItem;
                    if (item != null && item.Tag is double && (double)item.Tag <= 0) return item.Content as string;
                }
                return null;
            }
        }

        /// <summary>Cale les réglages de la grille de lignes de base sur la mise en page.</summary>
        private void SyncBaseline(PageSetup page)
        {
            if (_baselineBtn == null) return;
            _baselineBtn.IsChecked = page.BaselineGrid;
            _baselineShowBtn.IsChecked = page.ShowBaselineGrid;
            _baselineShowBtn.IsEnabled = page.BaselineGrid;
            _baselineStepCombo.IsEnabled = page.BaselineGrid;
            var autoPt = AutoBaselineStepPt();
            var autoLabel = BaselineStepLabel(0, autoPt);
            for (var i = 0; i < _baselineStepCombo.Items.Count && BaselineAutoLabelForProbe == autoLabel; i++)
            {
                var item = _baselineStepCombo.Items[i] as ComboBoxItem;
                if (item == null || !(item.Tag is double) || Math.Abs((double)item.Tag - page.BaselineStepPt) >= 0.01) continue;
                if (_baselineStepCombo.SelectedIndex != i) _baselineStepCombo.SelectedIndex = i;
                return;
            }
            // Un pas hors liste (venu d'un fichier) y entre, à sa place ; la liste se refait
            // aussi quand la valeur du pas « auto » a changé (autre écrit, autre style).
            var values = new List<double>(BaselineSteps);
            var listed = false;
            foreach (var value in values) if (Math.Abs(value - page.BaselineStepPt) < 0.01) listed = true;
            if (!listed) values.Add(page.BaselineStepPt);
            values.Sort();
            var syncing = _syncingPage;
            _syncingPage = true;
            try
            {
                _baselineStepCombo.Items.Clear();
                foreach (var value in values) _baselineStepCombo.Items.Add(new ComboBoxItem { Content = BaselineStepLabel(value, autoPt), Tag = value });
                for (var i = 0; i < values.Count; i++)
                    if (Math.Abs(values[i] - page.BaselineStepPt) < 0.01) _baselineStepCombo.SelectedIndex = i;
            }
            finally { _syncingPage = syncing; }
        }
        private ToggleButton _widowsBtn;              // Mise en page › Veuves/Orphelines : l'affichage des marqueurs (29/10)
        private Grid _pageGrid;                        // Marges et Taille — grisés pour un écrit de livre (29/10)
        private Control _decorSection;                 // Prépresse › en-tête et pied de page — grisés pour un écrit de livre (26/12 : l'ancien onglet Gabarit)
        private Control _baselineStack;                // Grille de lignes + Voir la grille — cachés sans « Repères d'impression » (26/12)
        private Control _trackingRule, _trackingPanel; // l'approche (Formatage depuis le 29/10), masquable par le profil (27/10)
        private Control _formatTab;                    // le panneau de l'onglet Formatage (sonde)
        private ToggleButton _marksBtn;
        private bool _syncingPage;
        private ComboBox _leadingCombo; // l'interligne du document (22/09)
        private static readonly double[] LeadingFactors = { 1, 1.25, 1.5, 1.75, 2 };

        /// <summary>Un réglage du document (l'interligne) a changé : le projet est modifié.</summary>
        public event Action DocumentSettingChanged;

        /// <summary>Onglet « Mise en page » (13/09) : marges, taille et
        /// colonnes en haut à gauche ; guides et numéros de ligne superposés ;
        /// césure et folio superposés. Le saut de page vit dans Insertion.</summary>
        private Control BuildPageSetupTab()
        {
            var panel = TabPanel();
            var setup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Top
            };
            panel.Children.Add(setup);

            // Marges et Taille superposés (13/09) : une grille de deux
            // rangées, libellés alignés, listes de même largeur.
            var pageGrid = new Grid { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 10, 0) };
            _pageGrid = pageGrid; // grisé pour un écrit de livre (29/10)
            pageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pageGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Buttons.Compact) });
            pageGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Buttons.Compact + 2) });
            setup.Children.Add(pageGrid);

            var marginsLabel = PageLabel("Marges");
            pageGrid.Children.Add(marginsLabel);
            _marginsCombo = new ComboBox
            {
                Width = 150,
                Height = Buttons.Compact,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                [ToolTip.TipProperty] = "Marges"
            };
            Grid.SetColumn(_marginsCombo, 1);
            _marginsCombo.Items.Add("Livre (20/20/30/20)");
            _marginsCombo.Items.Add("Uniformes (25 mm)");
            _marginsCombo.Items.Add("Étroites (12,7 mm)");
            _marginsCombo.Items.Add("Personnalisées…");
            _marginsCombo.SelectionChanged += OnMarginsComboChanged;
            pageGrid.Children.Add(_marginsCombo);

            var sizeLabel = PageLabel("Taille");
            sizeLabel.Margin = new Thickness(0, 2, 0, 0);
            Grid.SetRow(sizeLabel, 1);
            pageGrid.Children.Add(sizeLabel);
            _sizeComboPage = new ComboBox
            {
                Width = 150,
                Height = Buttons.Compact,
                Margin = new Thickness(4, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetRow(_sizeComboPage, 1);
            Grid.SetColumn(_sizeComboPage, 1);
            _sizeComboPage.Items.Add("A4 (21 × 29,7 cm)");
            _sizeComboPage.Items.Add("A5 (14,8 × 21 cm)");
            _sizeComboPage.Items.Add("Letter (21,6 × 27,9 cm)");
            _sizeComboPage.Items.Add("Livre (14 × 21,6 cm)");
            _sizeComboPage.Items.Add("Personnalisée…");
            _sizeComboPage.SelectionChanged += OnPageSizeComboChanged;
            pageGrid.Children.Add(_sizeComboPage);

            var columnsIcon = Icons.Make("text-columns-bold", 14, Chrome.SoftText) as Control;
            if (columnsIcon != null)
            {
                columnsIcon.VerticalAlignment = VerticalAlignment.Top;
                columnsIcon.Margin = new Thickness(0, 6, 0, 0);
                ToolTip.SetTip(columnsIcon, "Colonnes");
                setup.Children.Add(columnsIcon);
            }
            _columnsCombo = new ComboBox
            {
                Width = 46,
                Height = Buttons.Compact,
                Margin = new Thickness(4, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Top,
                [ToolTip.TipProperty] = "Colonnes"
            };
            _columnsCombo.Items.Add(1);
            _columnsCombo.Items.Add(2);
            _columnsCombo.Items.Add(3);
            _columnsCombo.Items.Add(4);
            _columnsCombo.SelectionChanged += delegate
            {
                if (_syncingPage || _project == null || _columnsCombo.SelectedItem == null) return;
                _pageSetup.Columns = (int)_columnsCombo.SelectedItem;
                AfterPageSetupEdit();
            };
            setup.Children.Add(_columnsCombo);
            // La GOUTTIÈRE (lot D, 05/12) : l'espace entre deux colonnes.
            _gutterCombo = new ComboBox
            {
                Width = 78,
                Height = Buttons.Compact,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Top,
                IsEnabled = false,
                [ToolTip.TipProperty] = "Gouttière : l'espace entre deux colonnes"
            };
            _gutterCombo.SelectionChanged += delegate
            {
                var chosen = _gutterCombo.SelectedItem as ComboBoxItem;
                if (_syncingPage || _project == null || chosen == null || !(chosen.Tag is double)) return;
                if (Math.Abs(_pageSetup.ColumnGapMm - (double)chosen.Tag) < 0.01) return;
                _pageSetup.ColumnGapMm = (double)chosen.Tag;
                AfterPageSetupEdit();
            };
            setup.Children.Add(_gutterCombo);

            panel.Children.Add(VerticalRuleTall());
            _guidesBtn = OneLineToggle("margins", "Marges", null);
            _guidesBtn.Click += delegate
            {
                if (_project == null) return;
                _pageSetup.ShowMarginGuides = _guidesBtn.IsChecked == true;
                AfterPageSetupEdit();
            };
            _lineNumbersBtn = OneLineToggle("list-numbers-bold", "Numéros de ligne", null);
            _lineNumbersBtn.Click += delegate
            {
                if (_project == null) return;
                _pageSetup.LineNumbers = _lineNumbersBtn.IsChecked == true;
                AfterPageSetupEdit();
            };
            // LE FOND PERDU (06/12, Rémi) : son cadre rouge autour de la page.
            _bleedBtn = OneLineToggle("bleed", "Fonds perdus",
                "Montre le fond perdu autour de la page, en rouge : ce qui dépasse le format fini et tombe à la coupe (celui du livre, 3 mm sinon) — à l'écran seulement");
            _bleedBtn.Click += delegate
            {
                if (_project == null) return;
                _pageSetup.ShowBleed = _bleedBtn.IsChecked == true;
                AfterPageSetupEdit();
            };
            panel.Children.Add(Stacked(_guidesBtn, _bleedBtn));

            // LA GRILLE DE LIGNES DE BASE (lot D, 05/12) : la poser, la voir, régler son pas.
            _baselineBtn = OneLineToggle("text-align-justify-bold", "Grille de lignes",
                "Pose chaque ligne du texte sur une grille régulière : les lignes de deux colonnes voisines, et celles du recto et du verso, tombent à la même hauteur");
            _baselineBtn.Click += delegate
            {
                if (_project == null) return;
                _pageSetup.BaselineGrid = _baselineBtn.IsChecked == true;
                AfterPageSetupEdit();
            };
            _baselineShowBtn = OneLineToggle("grid", "Voir la grille",
                "Montre la grille de lignes de base sur la page — à l'écran seulement, jamais à l'impression");
            _baselineShowBtn.IsEnabled = false;
            _baselineShowBtn.Click += delegate
            {
                if (_project == null) return;
                _pageSetup.ShowBaselineGrid = _baselineShowBtn.IsChecked == true;
                AfterPageSetupEdit();
            };
            _baselineStack = Stacked(_baselineBtn, _baselineShowBtn);
            panel.Children.Add(_baselineStack);
            _baselineStepCombo = new ComboBox
            {
                Width = 156,
                Height = Buttons.Compact,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Top,
                IsEnabled = false,
                [ToolTip.TipProperty] = "Le pas de la grille de lignes : l'interligne du style Corps (auto, sa valeur entre parenthèses), ou une valeur en points"
            };
            foreach (var value in BaselineSteps) _baselineStepCombo.Items.Add(new ComboBoxItem { Content = BaselineStepLabel(value), Tag = value });
            _baselineStepCombo.SelectedIndex = 0;
            _baselineStepCombo.SelectionChanged += delegate
            {
                var chosen = _baselineStepCombo.SelectedItem as ComboBoxItem;
                if (_syncingPage || _project == null || chosen == null || !(chosen.Tag is double)) return;
                if (Math.Abs(_pageSetup.BaselineStepPt - (double)chosen.Tag) < 0.01) return;
                _pageSetup.BaselineStepPt = (double)chosen.Tag;
                AfterPageSetupEdit();
            };
            panel.Children.Add(_baselineStepCombo);

            panel.Children.Add(VerticalRuleTall());
            // Les lignes lâches vivent dans Formatage depuis le 29/10 (Rémi),
            // avec l'approche — BuildLooseLinesButton.
            _folioBtn = OneLineToggle("numbered", "Folio", null);
            _folioBtn.Click += delegate
            {
                if (_project == null) return;
                _pageSetup.FooterPageNumbers = _folioBtn.IsChecked == true;
                AfterPageSetupEdit();
            };
            // Veuves/Orphelines (29/10, Rémi) : afficher ou cacher les
            // MARQUEURS du détecteur — l'affichage seul, la composition ne
            // bouge pas. Actif par défaut ; caché pour un profil sans
            // détecteur (Écrivain·e).
            _widowsBtn = OneLineToggle(_widowsIcon, "Veuves/Orphelines",
                "Afficher ou masquer les marqueurs de veuves et d'orphelines");
            _widowsBtn.IsChecked = Marabook.Settings.AppSettings.ShowWidowMarks;
            _widowsBtn.IsVisible = Profiles.Enabled(Profiles.Widows);
            _widowsBtn.Click += delegate { ApplyWidowMarks(_widowsBtn.IsChecked == true); };
            panel.Children.Add(Stacked(_lineNumbersBtn, _folioBtn));
            panel.Children.Add(_widowsBtn);
            return panel;
        }

        /// <summary>Lignes lâches (09/10) : à la place du bouton « Césure »
        /// (retiré : la césure se règle par style). Une bande jaune derrière
        /// chaque ligne dont la justification a dû au moins doubler les
        /// espaces — écran seulement, réglage de la machine, pas du document.
        /// Dans Formatage depuis le 29/10.</summary>
        private ToggleButton BuildLooseLinesButton()
        {
            var looseGesture = Marabook.Settings.AppSettings.Gesture("loose-lines");
            _looseBtn = OneLineToggle("highlighter-line", "Lignes lâches",
                "Afficher ou masquer les lignes lâches" + (string.IsNullOrEmpty(looseGesture) ? "" : " (" + Marabook.Settings.AppSettings.DisplayGesture(looseGesture) + ")"));
            _looseBtn.IsChecked = Marabook.Settings.AppSettings.ShowLooseLines;
            ComposedRenderer.ShowLooseLines = Marabook.Settings.AppSettings.ShowLooseLines;
            _looseBtn.Click += delegate { ApplyLooseLines(_looseBtn.IsChecked == true); };
            _looseBtn.IsVisible = Profiles.Enabled(Profiles.LooseLines);
            _looseBtn.VerticalAlignment = VerticalAlignment.Center;
            return _looseBtn;
        }

        /// <summary>Le réglage des marqueurs de veuves et d'orphelines posé
        /// partout : réglages, dessinateur (qui tient aussi compte du mode
        /// calme et du profil), pages redessinées.</summary>
        private void ApplyWidowMarks(bool visible)
        {
            Marabook.Settings.AppSettings.ShowWidowMarks = visible;
            Marabook.Settings.AppSettings.Save();
            if (_widowsBtn != null) _widowsBtn.IsChecked = visible;
            ComposedRenderer.ShowWidowMarks = WidowMarksWanted();
            if (_composed != null) _composed.RedrawPages();
        }

        /// <summary>Les marqueurs se dessinent hors du mode calme, pour un
        /// profil qui a le détecteur, et si le bouton les veut (29/10).</summary>
        private bool WidowMarksWanted()
        {
            return !_calm && Profiles.Enabled(Profiles.Widows) && Marabook.Settings.AppSettings.ShowWidowMarks;
        }

        /// <summary>Sonde (29/10).</summary>
        public bool WidowMarksShownForProbe { get { return _widowsBtn != null && _widowsBtn.IsChecked == true && ComposedRenderer.ShowWidowMarks; } }
        public bool WidowMarksButtonVisibleForProbe { get { return _widowsBtn != null && _widowsBtn.IsVisible; } }
        public void ToggleWidowMarksForProbe() { ApplyWidowMarks(!Marabook.Settings.AppSettings.ShowWidowMarks); }
        public bool DecorSectionEnabledForProbe { get { return _decorSection != null && _decorSection.IsEffectivelyEnabled; } }
        internal Control DecorSectionForProbe { get { return _decorSection; } }
        internal bool PrintMarksShownForProbe { get { return _bleedBtn != null && _bleedBtn.IsVisible && _baselineStack.IsVisible && _baselineStepCombo.IsVisible; } }
        public bool PageGridEnabledForProbe { get { return _pageGrid != null && _pageGrid.IsEnabled; } }
        public bool TrackingInFormatTabForProbe { get { return _trackingPanel != null && _looseBtn != null && _formatTab != null && IsInside(_trackingPanel, _formatTab) && IsInside(_looseBtn, _formatTab); } }
        public string RibbonTabHeadersForProbe
        {
            get
            {
                var heads = new System.Collections.Generic.List<string>();
                if (_ribbonTabs != null)
                    foreach (var item in _ribbonTabs.Items) { var tab = item as TabItem; if (tab != null) heads.Add(tab.Header as string); }
                return string.Join("|", heads.ToArray());
            }
        }

        private static bool IsInside(Control child, Control ancestor)
        {
            for (Visual v = child; v != null; v = v.GetVisualParent()) if (ReferenceEquals(v, ancestor)) return true;
            // Pas encore dans l'arbre visuel (onglet jamais montré) : l'arbre logique.
            for (ILogical l = child; l != null; l = l.LogicalParent) if (ReferenceEquals(l, ancestor)) return true;
            return false;
        }

        /// <summary>Le profil (1.1.0) : « Lignes lâches » et « Lien vers une fiche »
        /// se cachent ; les lignes lâches ne se dessinent plus tant qu'elles sont
        /// cachées (le réglage reste), le bouton « Plan » suit les plans.</summary>
        public void ApplyProfile()
        {
            var loose = Profiles.Enabled(Profiles.LooseLines); // « Options d'espacement » : lignes lâches ET approche
            if (_looseBtn != null) _looseBtn.IsVisible = loose;
            if (_trackingRule != null) _trackingRule.IsVisible = loose;
            if (_trackingPanel != null) _trackingPanel.IsVisible = loose;
            if (_widowsBtn != null) _widowsBtn.IsVisible = Profiles.Enabled(Profiles.Widows); // le bouton Veuves/Orphelines (29/10)
            ComposedRenderer.ShowWidowMarks = WidowMarksWanted(); // le détecteur de veuves / orphelines
            // Les repères d'impression (26/12) : fonds perdus, grille de lignes et son pas, « Voir la grille » — cachés
            // sans la fonction. Un écrit calé sur la grille GARDE sa composition ; seuls les repères dessinés s'effacent.
            var marks = Profiles.Enabled(Profiles.PrintMarks);
            if (_bleedBtn != null) _bleedBtn.IsVisible = marks;
            if (_baselineStack != null) _baselineStack.IsVisible = marks;
            if (_baselineStepCombo != null) _baselineStepCombo.IsVisible = marks;
            if (ComposedRenderer.ShowPrintMarks != marks)
            {
                ComposedRenderer.ShowPrintMarks = marks;
                if (_composed != null && ComposedActive && _item != null) _composed.RefreshComposition(); // le fond perdu élargit l'espace entre les pages
            }
            if (_composed != null) _composed.SetLooseLines(loose && Marabook.Settings.AppSettings.ShowLooseLines); // redessine les pages (marqueurs compris)
            if (_linkBtn != null) _linkBtn.IsVisible = Profiles.Enabled(Profiles.Sheets);
            RefreshPlanButton();
        }

        /// <summary>Le réglage des lignes lâches posé partout : réglages,
        /// dessinateur, pages redessinées.</summary>
        private void ApplyLooseLines(bool visible)
        {
            Marabook.Settings.AppSettings.ShowLooseLines = visible;
            Marabook.Settings.AppSettings.Save();
            _looseBtn.IsChecked = visible;
            _composed.SetLooseLines(visible);
        }

        /// <summary>Sonde (09/10).</summary>
        public bool LooseLinesShownForProbe { get { return _looseBtn != null && _looseBtn.IsChecked == true && ComposedRenderer.ShowLooseLines; } }
        public void ToggleLooseLinesForProbe() { ApplyLooseLines(!Marabook.Settings.AppSettings.ShowLooseLines); }

        /// <summary>Sonde (29/10) : montre l'onglet du ruban qui porte cet
        /// en-tête (« Formatage »…), pour que ses boutons soient dans l'arbre
        /// visuel ; vrai s'il existe.</summary>
        /// <summary>Sonde (1/11) : l'en-tête de l'onglet du ruban choisi, ou null.</summary>
        public string RibbonTabForProbe
        {
            get
            {
                var tab = _ribbonTabs == null ? null : _ribbonTabs.SelectedItem as TabItem;
                return tab == null ? null : tab.Header as string;
            }
        }

        internal string WidowsIconForProbe { get { return _widowsIcon; } }
        private const string _widowsIcon = "paragraph-bold"; // le « ¶ » de ses marqueurs : ce bouton n'alerte de rien (26/12)
        internal ToggleButton BoldToggleForProbe { get { return _boldBtn; } }
        internal ToggleButton LineNumbersToggleForProbe { get { return _lineNumbersBtn; } }
        /// <summary>Sonde : l'onglet choisi par son rang, comme le fait la sélection d'une image.</summary>
        internal int RibbonIndexForProbe { get { return _ribbonTabs.SelectedIndex; } set { _ribbonTabs.SelectedIndex = value; } }

        internal string SelectedRibbonTabForProbe
        {
            get { var tab = _ribbonTabs == null ? null : _ribbonTabs.SelectedItem as TabItem; return tab == null ? null : tab.Header as string; }
        }

        public bool SelectRibbonTabForProbe(string header)
        {
            if (_ribbonTabs == null) return false;
            foreach (var item in _ribbonTabs.Items)
            {
                var tab = item as TabItem;
                if (tab == null || !Equals(tab.Header, header)) continue;
                _ribbonTabs.SelectedItem = tab;
                return true;
            }
            return false;
        }

        private TextBlock PageLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Chrome.SoftText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private async void OnMarginsComboChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingPage || _project == null || _marginsCombo.SelectedIndex < 0) return;
            var page = _pageSetup;
            if (_marginsCombo.SelectedIndex == 0) SetMarginsMm(page, 20, 20, 30, 20);
            else if (_marginsCombo.SelectedIndex == 1) SetMarginsMm(page, 25, 25, 25, 25);
            else if (_marginsCombo.SelectedIndex == 2) SetMarginsMm(page, 12.7, 12.7, 12.7, 12.7);
            else
            {
                // En millimètres (22/09), comme partout où l'on parle de marges.
                var values = await NumbersDialog.Ask(Ui.OwnerOf(this), "Marges (mm)",
                    new[]
                    {
                        "De tête (marge haute)",
                        "De pied (marge basse)",
                        "Petit fond (côté reliure)",
                        "Grand fond (côté extérieur)"
                    },
                    new[] { page.MarginTopMm, page.MarginBottomMm, page.MarginLeftMm, page.MarginRightMm },
                    5, 100);
                if (values == null) { SyncPageTab(); return; }
                SetMarginsMm(page, values[0], values[1], values[2], values[3]);
            }
            AfterPageSetupEdit();
        }

        private static void SetMarginsMm(PageSetup page, double top, double bottom, double left, double right)
        {
            page.MarginTopMm = top;
            page.MarginBottomMm = bottom;
            page.MarginLeftMm = left;
            page.MarginRightMm = right;
        }

        private async void OnPageSizeComboChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingPage || _project == null || _sizeComboPage.SelectedIndex < 0) return;
            var page = _pageSetup;
            if (_sizeComboPage.SelectedIndex == 0) { page.PageWidthMm = 210; page.PageHeightMm = 297; }
            else if (_sizeComboPage.SelectedIndex == 1) { page.PageWidthMm = 148; page.PageHeightMm = 210; }
            else if (_sizeComboPage.SelectedIndex == 2) { page.PageWidthMm = 216; page.PageHeightMm = 279; }
            else if (_sizeComboPage.SelectedIndex == 3) { page.PageWidthMm = 140; page.PageHeightMm = 216; }
            else
            {
                var values = await NumbersDialog.Ask(Ui.OwnerOf(this), "Taille de page (cm)",
                    new[] { "Largeur", "Hauteur" },
                    new[] { page.PageWidthMm / 10, page.PageHeightMm / 10 }, 5, 100);
                if (values == null) { SyncPageTab(); return; }
                page.PageWidthMm = values[0] * 10;
                page.PageHeightMm = values[1] * 10;
            }
            AfterPageSetupEdit();
        }

        private void AfterPageSetupEdit()
        {
            SyncPageTab();
            if (ComposedActive) _composed.RefreshComposition();
            SyncBaseline(_pageSetup); // le pas « auto » se relit sur la composition neuve
            var handler = PageSetupChanged;
            if (handler != null) handler();
        }

        // Boutons du ruban à icône seule : CARRÉS (26 × 26, b43).
        private static Button IconButton(string iconName, string tooltip)
        {
            return new Button
            {
                Content = Icons.Make(iconName, 14, Chrome.Ink),
                [ToolTip.TipProperty] = tooltip,
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false
            };
        }

        private ToggleButton IconToggle(string iconName, string tooltip)
        {
            return new ToggleButton
            {
                Classes = { Marabook.App.Theme.Owned },
                Content = Icons.Make(iconName, 14, Chrome.Ink),
                [ToolTip.TipProperty] = tooltip,
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false
            };
        }

        private ToggleButton ListToggle(string label, string tooltip)
        {
            return new ToggleButton
            {
                Classes = { Marabook.App.Theme.Owned },
                Content = new TextBlock { Text = label, FontSize = 13 },
                [ToolTip.TipProperty] = tooltip,
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false
            };
        }

        private ToggleButton FormatToggle(string label, string tooltip,
            bool bold, bool italic, bool underline, bool strike)
        {
            // Icônes vectorielles embarquées (jeu Phosphor).
            var icon = bold ? "text-b-bold"
                     : italic ? "text-italic-bold"
                     : underline ? "text-underline-bold"
                     : "text-strikethrough-bold";
            var toggle = new ToggleButton
            {
                Classes = { Marabook.App.Theme.Owned },
                [ToolTip.TipProperty] = tooltip,
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false
            };
            DressToggle(toggle, icon, 14);
            return toggle;
        }

        // Le POINT JAUNE des bascules (0.50.0) : visible quand la sélection
        // mélange l'attribut (gras ici, pas là) — le bouton reste décoché.
        private readonly Dictionary<ToggleButton, Ellipse> _mixedDots
            = new Dictionary<ToggleButton, Ellipse>();

        /// <summary>Le contenu d'une bascule de format : l'icône, et le point
        /// jaune en haut à droite, caché tant que l'état n'est pas mixte.</summary>
        private void DressToggle(ToggleButton toggle, string icon, double size)
        {
            var grid = new Grid();
            grid.Children.Add(Icons.Make(icon, size, Chrome.Ink));
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = new SolidColorBrush(Color.FromRgb(0xF2, 0xC2, 0x1B)),
                Stroke = Chrome.PaperBg,
                StrokeThickness = 1,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -3, -3, 0),
                IsVisible = false,
                IsHitTestVisible = false
            };
            grid.Children.Add(dot);
            toggle.Content = grid;
            _mixedDots[toggle] = dot;
        }

        /// <summary>Coche pour « tout », décoche pour « rien », décoche ET
        /// allume le point pour « mixte » (null).</summary>
        private void SetToggleState(ToggleButton toggle, bool? state)
        {
            toggle.IsChecked = state == true;
            Ellipse dot;
            if (_mixedDots.TryGetValue(toggle, out dot))
                dot.IsVisible = state.HasValue ? false : true;
        }

        /// <summary>Only the weights the current font really ships, with a
        /// check mark on the (uniform) weight of the selection.</summary>
        private void BuildWeightMenu(ContextMenu menu)
        {
            menu.Items.Clear();
            var family = CurrentFontFamily();
            var available = AvailableWeights(family);
            var current = CurrentWeightName(); // null = Normal, "mixed" = pas de coche

            string[] labels = { "Fin", "Normal", "Moyen", "Demi-gras", "Gras", "Noir" };
            string[] weights = { "Light", null, "Medium", "SemiBold", "Bold", "Black" };
            for (var i = 0; i < labels.Length; i++)
            {
                // Normal et Gras existent toujours (WPF les synthétise au besoin).
                var weight = weights[i];
                if (weight != null && weight != "Bold" && !available.Contains(weight)) continue;
                var entry = new MenuItem
                {
                    Header = labels[i],
                    FontWeight = weight == null ? FontWeight.Normal : (FontWeight)TextWeights.Parse(weight),
                    IsChecked = current != "mixed"
                        && ((weight == null && current == null) || weight == current)
                };
                var weightRef = weight;
                entry.Click += delegate { ApplyWeight(weightRef); };
                menu.Items.Add(entry);
            }
        }

        private static HashSet<string> AvailableWeights(string family)
        {
            var set = new HashSet<string>();
            try
            {
                // Avalonia n'énumère pas les styles d'une famille : on demande
                // chaque graisse et l'on garde celles rendues sans simulation.
                foreach (var weight in new[] { 100, 200, 300, 400, 500, 600, 700, 800, 900 })
                {
                    IGlyphTypeface glyphs;
                    if (!FontManager.Current.TryGetGlyphTypeface(new Typeface(new FontFamily(family), FontStyle.Normal, (FontWeight)weight), out glyphs)) continue;
                    if ((int)glyphs.Weight != weight || (glyphs.FontSimulations & FontSimulations.Bold) != 0) continue;
                    var name = TextWeights.Name(weight);
                    if (name != null) set.Add(name);
                }
            }
            catch { }
            return set;
        }

        private string CurrentFontFamily()
        {
            if (ComposedActive)
            {
                var family = _composed.GetCaretFontFamily();
                if (family != null) return family;
            }
            return _styles.Body.FontFamily;
        }

        private string CurrentWeightName()
        {
            return ComposedActive ? _composed.GetSelectionWeightName() : "mixed";
        }

        private void ApplyWeight(string weight)
        {
            if (_item == null || !ComposedActive) return;
            _composed.ApplyWeight(weight);
            _composed.FocusSurface();
        }

        private ToggleButton AlignToggle(string align, string tooltip)
        {
            var button = new ToggleButton
            {
                Classes = { Marabook.App.Theme.Owned },
                Content = Icons.Make("text-align-" + align + "-bold", 14, Chrome.Ink),
                [ToolTip.TipProperty] = tooltip,
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false,
                Tag = align
            };
            button.Click += delegate
            {
                if (ComposedActive) { _composed.ApplyAlign(align); _composed.FocusSurface(); }
            };
            return button;
        }

        /// <summary>Tiny alignment icon: four bars whose widths sketch the mode.</summary>
        private Control AlignIcon(string align)
        {
            var panel = new StackPanel { Width = 14 };
            var widths = align == "center" ? new double[] { 14, 10, 14, 8 }
                       : align == "right" ? new double[] { 14, 10, 14, 8 }
                       : align == "justify" ? new double[] { 14, 14, 14, 14 }
                       : new double[] { 14, 10, 14, 8 };
            var alignment = align == "center" ? HorizontalAlignment.Center
                          : align == "right" ? HorizontalAlignment.Right
                          : HorizontalAlignment.Left;
            foreach (var width in widths)
                panel.Children.Add(new Border
                {
                    Height = 2,
                    Width = width,
                    Background = Chrome.Ink,
                    Margin = new Thickness(0, 1, 0, 1),
                    HorizontalAlignment = alignment
                });
            return panel;
        }

        private static Border VerticalRule()
        {
            return new Border
            {
                Width = 1,
                Background = Chrome.Border,
                Margin = new Thickness(7, 2, 7, 2)
            };
        }

        // --------------------------------------- le ruban à deux lignes (b28)

        /// <summary>Une rangée d'un bloc empilé du ruban.</summary>
        private static StackPanel RibbonRow()
        {
            return new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 1, 0, 1)
            };
        }

        /// <summary>LA hauteur du contenu des onglets (13/09) : tous les
        /// onglets la partagent, le ruban ne saute plus d'un onglet à
        /// l'autre ; les grands carrés la prennent entière, deux boutons
        /// d'une ligne (26 px) s'y superposent.</summary>
        public const double RibbonHeight = 56;

        /// <summary>Le panneau d'un onglet (17/09) : une ligne de RibbonHeight
        /// par défaut ; fenêtre étroite, les sections (entre deux séparateurs)
        /// descendent d'une ligne au lieu d'être rognées — voir RibbonPanel.</summary>
        private static RibbonPanel TabPanel()
        {
            return new RibbonPanel
            {
                Margin = new Thickness(8, 3, 8, 3),
                LineHeight = RibbonHeight
            };
        }

        /// <summary>Séparateur vertical courant sur toute la hauteur — et
        /// frontière de section pour le repli du RibbonPanel.</summary>
        private static Border VerticalRuleTall()
        {
            return new Border
            {
                Width = 1,
                Height = RibbonHeight - 6,
                Background = Chrome.Border,
                Margin = new Thickness(7, 3, 7, 3),
                VerticalAlignment = VerticalAlignment.Top,
                Tag = RibbonPanel.SeparatorTag
            };
        }

        /// <summary>Un bouton d'UNE ligne du ruban (13/09) : icône + libellé,
        /// 26 px, fond papier et contour (un bouton se distingue d'un
        /// glyphe), aligné en haut à gauche de sa section.</summary>
        private static Button OneLine(string icon, string label, string tooltip)
        {
            var button = Buttons.IconText(icon, label, tooltip, Buttons.Compact, Buttons.Look.Outline);
            button.Margin = new Thickness(0, 0, 4, 0);
            button.VerticalAlignment = VerticalAlignment.Top;
            button.HorizontalContentAlignment = HorizontalAlignment.Left; // icône + texte à gauche, même dans une pile
            return button;
        }

        private static ToggleButton OneLineToggle(string icon, string label, string tooltip)
        {
            var button = Buttons.IconTextToggle(icon, label, tooltip, Buttons.Compact, Buttons.Look.Outline);
            button.Margin = new Thickness(0, 0, 4, 0);
            button.VerticalAlignment = VerticalAlignment.Top;
            button.HorizontalContentAlignment = HorizontalAlignment.Left; // icône + texte à gauche, même dans une pile
            return button;
        }

        private static ToggleButton OneLineTextToggle(string label, string tooltip)
        {
            var button = Buttons.TextToggle(label, tooltip, Buttons.Compact, Buttons.Look.Outline);
            button.Margin = new Thickness(0, 0, 4, 0);
            button.VerticalAlignment = VerticalAlignment.Top;
            button.HorizontalContentAlignment = HorizontalAlignment.Left; // icône + texte à gauche, même dans une pile
            return button;
        }

        /// <summary>Deux boutons d'une ligne superposés, même largeur (la
        /// pile verticale étire au plus large), collés en haut.</summary>
        private static StackPanel Stacked(Control top, Control bottom)
        {
            top.Margin = new Thickness(0, 0, 4, 2);
            bottom.Margin = new Thickness(0, 0, 4, 0);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            stack.Children.Add(top);
            stack.Children.Add(bottom);
            return stack;
        }

        /// <summary>Le grand carré du ruban : toute la hauteur.</summary>
        private static Button BigSquare(string icon, string label, string tooltip)
        {
            var button = Buttons.Big(icon, label, tooltip, RibbonHeight, Buttons.Look.Outline);
            button.Margin = new Thickness(0, 0, 4, 0);
            return button;
        }

        private static ToggleButton BigSquareToggle(string icon, string label, string tooltip)
        {
            var button = Buttons.BigToggle(icon, label, tooltip, RibbonHeight, Buttons.Look.Outline);
            button.Margin = new Thickness(0, 0, 4, 0);
            return button;
        }

        private Button PaletteButton(string tooltip, bool isForeground)
        {
            var button = new Button
            {
                [ToolTip.TipProperty] = tooltip,
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(1, 0, 1, 0),
                Focusable = false,
                Content = Icons.Make(isForeground ? "palette" : "highlighter-line", 14, Chrome.Accent)
            };
            var menu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = button };
            button.ContextMenu = menu;
            button.Click += delegate
            {
                BuildPaletteMenu(menu, isForeground); // custom colors live per project
                Ui.ShowMenu(menu, button);
            };
            return button;
        }

        /// <summary>Rebuilt at each opening: the project's custom colors first,
        /// then « Nouvelle couleur… », then the standard palette.</summary>
        private void BuildPaletteMenu(ContextMenu menu, bool isForeground)
        {
            menu.Items.Clear();
            AddColorEntry(menu, isForeground ? "Automatique" : "Aucun", null, isForeground);

            // La palette de l'auteur (22/11) : ses couleurs personnalisées, sous leur nom.
            var customs = ColorMenus.Customs(_project);
            if (customs.Count > 0)
            {
                menu.Items.Add(new Separator());
                foreach (var hex in customs)
                    AddColorEntry(menu, ColorPalette.Label(hex), hex, isForeground);
            }
            var custom = new MenuItem { Header = "Nouvelle couleur…" };
            custom.Click += async delegate
            {
                var hex = await ColorDialog.Ask(Ui.OwnerOf(this)); // elle rejoint la palette
                if (hex == null) return;
                ApplyPaletteColor(hex, isForeground);
            };
            menu.Items.Add(custom);
            menu.Items.Add(new Separator());

            foreach (var color in isForeground ? ColorPalette.General : ColorPalette.Highlights)
                AddColorEntry(menu, color.Name, color.Hex, isForeground);
        }

        private void ApplyPaletteColor(string hex, bool isForeground)
        {
            if (!ComposedActive) return;
            if (isForeground) _composed.ApplyColor(hex);
            else _composed.ApplyHighlight(hex);
            _composed.FocusSurface();
        }

        private void AddColorEntry(ContextMenu menu, string label, string hex, bool isForeground)
        {
            var entry = new MenuItem { Header = label };
            if (hex != null)
                entry.Icon = new Border
                {
                    Width = 14,
                    Height = 14,
                    CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(Ink.Parse(hex).ToColor()),
                    BorderBrush = Chrome.Border,
                    BorderThickness = new Thickness(1)
                };
            entry.Click += delegate { ApplyPaletteColor(hex, isForeground); };
            menu.Items.Add(entry);
        }

    }
}
