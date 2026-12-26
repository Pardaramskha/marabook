using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Globalization;
using System.IO;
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

using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>MainWindow, partie « images ». L'image sélectionnée dans un
    /// écrit a SON onglet au rail (05/12/2026, Rémi : « un menu du rail
    /// réservé pour les images plutôt que le menu général ») — l'icône
    /// d'« Insérer une image », juste sous le Général. Avant, ses propriétés
    /// prenaient provisoirement la place du Général.
    ///
    /// Le panneau a DEUX MODES (lot B, voulu par Rémi : se rapprocher
    /// d'InDesign ne doit rien retirer à l'image toute simple) :
    /// — SIMPLE : l'image de toujours — nom, taille, résolution, légende,
    ///   crédit, texte alternatif, remplacer, enregistrer ;
    /// — CADRE (avancé) : le cadre et son contenu sont deux choses — position
    ///   et taille au millimètre, rognage non destructif, rotation, miroirs,
    ///   habillage et ses marges, bordure, coins, ombre, opacité, verrou.
    /// Repasser en simple endort les réglages du cadre sans les perdre.</summary>
    public partial class MainWindow
    {
        private Border _imageHost;                       // l'hôte du panneau, dans la colonne de droite
        private RightPanel _panelBeforeImage = RightPanel.Inspector; // l'onglet à rendre quand l'image est lâchée
        private TextRun _imagePanelRun;                  // l'image que le panneau montre
        private bool _imagePanelFramed, _imagePanelReadOnly;
        private int _imagePanelColumns = 1;              // les colonnes du texte quand le panneau a été bâti (lot D)
        private bool _imageSyncing;                      // le panneau se remplit : ses champs ne répondent pas
        private readonly List<Action<SelectedImageInfo>> _imageRefreshers = new List<Action<SelectedImageInfo>>();

        /// <summary>Une image est sélectionnée dans l'écrit ouvert : son onglet du rail est disponible.</summary>
        private bool HasImagePanel
        {
            get { return _editor != null && _editor.IsVisible && _editor.HasSelectedImage; }
        }

        public bool HasImagePanelForProbe { get { return HasImagePanel; } }
        public Control ImagePanelForProbe { get { return _imageHost; } }

        private void BuildImagePanelHost(Grid grid)
        {
            _imageHost = new Border
            {
                [!Border.BackgroundProperty] = Skin.SidePanelBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                IsVisible = false
            };
            Grid.SetColumn(_imageHost, 4);
            grid.Children.Add(_imageHost);
        }

        /// <summary>L'image sélectionnée a changé. Sélectionnée : son panneau
        /// se bâtit et — si la colonne de droite est ouverte — prend sa place,
        /// l'onglet d'avant étant retenu. Lâchée : l'onglet d'avant revient.
        /// La colonne repliée reste repliée : seul l'onglet s'allume.</summary>
        private void UpdateInspectorForImage()
        {
            if (_imageHost == null) return;
            var info = _editor == null || _editor.IsVisible == false ? null : _editor.SelectedImageInfo();
            if (info == null)
            {
                _imagePanelRun = null;
                _imageRefreshers.Clear();
                if (AppSettings.RightPanel == RightPanel.Image) RestorePanelAfterImage();
                else UpdateRail();
                return;
            }
            ShowImagePanel(info);
            // Rail verrouillé : rien ne s'ouvre tout seul — l'onglet s'allume, on y vient d'un clic.
            if (!AppSettings.RailLocked && AppSettings.RightPanel != RightPanel.Image && AppSettings.RightPanel != RightPanel.None && DisplayedRightPanel() != RightPanel.None)
            {
                _panelBeforeImage = AppSettings.RightPanel;
                SetRightPanel(RightPanel.Image);
            }
            UpdateRail();
        }

        /// <summary>Double-clic sur l'image, ou « Réglages de l'image… » : le panneau s'ouvre, colonne repliée ou non.</summary>
        private void OpenImagePanel()
        {
            var info = _editor == null || _editor.IsVisible == false ? null : _editor.SelectedImageInfo();
            if (info == null) return;
            ShowImagePanel(info);
            if (AppSettings.RightPanel != RightPanel.Image)
            {
                if (AppSettings.RightPanel != RightPanel.None) _panelBeforeImage = AppSettings.RightPanel;
                SetRightPanel(RightPanel.Image);
            }
            UpdateRail();
        }

        private void RestorePanelAfterImage()
        {
            AppSettings.RightPanel = _panelBeforeImage == RightPanel.Image ? RightPanel.Inspector : _panelBeforeImage;
            AppSettings.Save();
            ApplyPanelVisibility();
        }

        /// <summary>Le panneau montre cette image : rebâti quand l'image, son
        /// mode ou son verrou de lecture changent ; sinon ses champs suivent.</summary>
        private void ShowImagePanel(SelectedImageInfo info)
        {
            if (ReferenceEquals(info.Run, _imagePanelRun) && info.Layout.Framed == _imagePanelFramed && info.ReadOnly == _imagePanelReadOnly && info.Columns == _imagePanelColumns && _imageHost.Child != null)
            {
                RefreshImagePanel(info);
                return;
            }
            _imagePanelRun = info.Run;
            _imagePanelFramed = info.Layout.Framed;
            _imagePanelColumns = info.Columns;
            _imagePanelReadOnly = info.ReadOnly;
            _imageRefreshers.Clear();
            _imageSyncing = true;
            try
            {
                _imageHost.Child = new ScrollViewer
                {
                    [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                    [ScrollViewer.HorizontalScrollBarVisibilityProperty] = ScrollBarVisibility.Disabled,
                    Content = BuildImagePanel(info)
                };
            }
            finally { _imageSyncing = false; }
            RefreshImagePanel(info);
        }

        /// <summary>L'image sélectionnée a été déplacée, redimensionnée ou
        /// réglée : les champs du panneau suivent, sans le reconstruire (un
        /// champ où l'on tape garderait mal le clavier).</summary>
        private void RefreshInspectorImageSize()
        {
            if (_imageHost == null || _editor == null || _imagePanelRun == null) return;
            var info = _editor.SelectedImageInfo();
            if (info == null) return;
            if (!ReferenceEquals(info.Run, _imagePanelRun) || info.Layout.Framed != _imagePanelFramed || info.Columns != _imagePanelColumns) { ShowImagePanel(info); return; }
            RefreshImagePanel(info);
        }

        private void RefreshImagePanel(SelectedImageInfo info)
        {
            if (_imageSyncing) return;
            _imageSyncing = true;
            try { foreach (var refresh in _imageRefreshers.ToArray()) refresh(info); }
            finally { _imageSyncing = false; }
        }

        /// <summary>Un réglage du panneau : appliqué à l'image sélectionnée
        /// (un cran d'annulation ; « key » enchaîne les changements d'un même
        /// curseur en un seul cran), le projet est marqué modifié.</summary>
        private void EditImage(Action<ImageLayout> change, string key = null)
        {
            if (_imageSyncing || _editor == null) return;
            if (_editor.EditSelectedImage(change, key)) MarkDirty();
        }

        // ============================================================ aides de construction

        private static TextBlock InspectorLabel(string text, double topMargin)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, topMargin, 0, 4)
            };
        }

        private static TextBlock InspectorValue(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Chrome.Ink,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
        }

        /// <summary>Les sections dépliantes du panneau en cours, par leur clé : de quoi les ouvrir ou les fermer d'ailleurs (sondes).</summary>
        private readonly Dictionary<string, Action<bool>> _imageFolds = new Dictionary<string, Action<bool>>();

        internal void SetImageFoldForProbe(string key, bool open)
        {
            Action<bool> set;
            if (_imageFolds.TryGetValue(key, out set)) set(open);
        }

        /// <summary>UNE SECTION DÉPLIANTE du mode cadre (05/12) : un filet, puis
        /// un en-tête à chevron qui ouvre et referme son contenu — sans quoi la
        /// colonne du panneau ne tient plus dans le rail. L'état de chaque
        /// section est gardé d'une image à l'autre et d'une séance à l'autre.
        /// Rend le corps de la section, à remplir.</summary>
        private StackPanel ImageFold(Panel host, string key, string title)
        {
            var open = AppSettings.ImageFoldOpen(key);
            var block = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            block.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 0, 0, 6) });
            var chevron = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(open ? "M0,0 L4,4 8,0" : "M0,0 L4,4 0,8"),
                Stroke = Chrome.SoftText,
                StrokeThickness = 1.6,
                Width = 9,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 6, 0)
            };
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(chevron);
            header.Children.Add(new TextBlock { Text = title, Foreground = Chrome.Ink, FontSize = 12, FontWeight = FontWeight.SemiBold });
            var toggle = new Border
            {
                Background = Brushes.Transparent, // la ligne entière se clique
                Cursor = new Cursor(StandardCursorType.Hand),
                Padding = new Thickness(0, 3, 0, 3),
                Child = header,
                Tag = "image-fold-" + key
            };
            var body = new StackPanel { IsVisible = open, Margin = new Thickness(0, 0, 0, 2), Tag = "image-fold-body-" + key };
            Action<bool> set = delegate(bool now)
            {
                body.IsVisible = now;
                chevron.Data = Geometry.Parse(now ? "M0,0 L4,4 8,0" : "M0,0 L4,4 0,8");
                if (AppSettings.ImageFoldOpen(key) == now) return;
                AppSettings.SetImageFold(key, now);
                AppSettings.Save();
            };
            toggle.PointerPressed += delegate { set(!body.IsVisible); };
            _imageFolds[key] = set;
            block.Children.Add(toggle);
            block.Children.Add(body);
            host.Children.Add(block);
            return body;
        }

        /// <summary>Une liste de choix du panneau, liée à une valeur du placement (null = le premier choix).</summary>
        private ComboBox ImageChoice(string tag, string tooltip, string[] labels, string[] values,
            Func<ImageLayout, string> read, Action<ImageLayout, string> write)
        {
            var combo = new ComboBox
            {
                Tag = tag,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 4, 0, 0),
                ItemsSource = labels,
                [ToolTip.TipProperty] = tooltip
            };
            combo.SelectionChanged += delegate
            {
                if (_imageSyncing || combo.SelectedIndex < 0) return;
                var value = values[combo.SelectedIndex];
                EditImage(delegate(ImageLayout layout) { write(layout, value); });
            };
            _imageRefreshers.Add(delegate(SelectedImageInfo now) { combo.SelectedIndex = Math.Max(0, Array.IndexOf(values, read(now.Layout))); });
            return combo;
        }

        private Button ImageAction(string tag, string label, string tooltip, Action action)
        {
            var button = Buttons.Text(label, tooltip, Buttons.Bar, Buttons.Look.Outline);
            button.Tag = tag;
            button.Margin = new Thickness(0, 0, 6, 6);
            button.Click += delegate { action(); };
            return button;
        }

        private const double PxPerPt = 96.0 / 72.0;

        private static double Mm(double px) { return px / PageSetup.PxPerMm; }
        private static double Px(double mm) { return mm * PageSetup.PxPerMm; }

        private static string Cm(double px)
        {
            // En français, quel que soit le système (25/12) : un poste anglais écrivait « 25.4 cm ».
            return (px / PageSetup.PxPerMm / 10).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR"));
        }

        private static string SizeLabel(SelectedImageInfo info)
        {
            return Cm(info.WidthPx) + " × " + Cm(info.HeightPx) + " cm";
        }

        private static string FormatLabel(string extension)
        {
            switch ((extension ?? "").ToLowerInvariant())
            {
                case ".png": return "PNG";
                case ".jpg": case ".jpeg": return "JPEG";
                case ".gif": return "GIF";
                case ".bmp": return "BMP";
                case ".tif": case ".tiff": return "TIFF";
                case ".webp": return "WebP";
                case ".svg": return "SVG (vectoriel)";
                case "": return "inconnu";
                default: return extension.TrimStart('.').ToUpperInvariant();
            }
        }

        private static string Weight(byte[] bytes)
        {
            if (bytes == null) return "";
            if (bytes.Length >= 1024 * 1024)
                return (bytes.Length / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Mo";
            return Math.Max(1, bytes.Length / 1024) + " Ko";
        }

        /// <summary>Un champ de texte du panneau, lié à une propriété du placement.</summary>
        private TextBox ImageText(string tag, string tooltip, bool multiline, Func<ImageLayout, string> read, Action<ImageLayout, string> write)
        {
            var box = new TextBox { Tag = tag, [ToolTip.TipProperty] = tooltip };
            if (multiline)
            {
                box.AcceptsReturn = false;
                box.TextWrapping = TextWrapping.Wrap;
                box.MinHeight = 48;
            }
            box.TextChanged += delegate
            {
                var text = string.IsNullOrWhiteSpace(box.Text) ? null : box.Text;
                EditImage(delegate(ImageLayout layout) { write(layout, text); }, tag);
            };
            _imageRefreshers.Add(delegate(SelectedImageInfo info)
            {
                // Jamais sous les doigts : un champ où l'on tape n'est pas réécrit par ce qu'il vient de régler.
                if (box.IsFocused) return;
                var value = read(info.Layout) ?? "";
                if ((box.Text ?? "") != value) box.Text = value;
            });
            return box;
        }

        /// <summary>Un champ chiffré du panneau (flèches et saisie), lié à une valeur du placement.</summary>
        private SpinnerField ImageSpin(string tag, string label, double minimum, double maximum, double step, string tooltip,
            Func<SelectedImageInfo, double> read, Action<ImageLayout, double> write, Panel row)
        {
            var spin = new SpinnerField(0, minimum, maximum, step, tooltip) { Tag = tag, VerticalAlignment = VerticalAlignment.Center };
            spin.BoxWidth = 50;
            spin.ValueChanged += delegate(double value) { EditImage(delegate(ImageLayout layout) { write(layout, value); }, tag); };
            _imageRefreshers.Add(delegate(SelectedImageInfo info) { spin.Value = Math.Round(read(info), 2); });
            var cell = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 6) };
            cell.Children.Add(new TextBlock { Text = label, Foreground = Chrome.SoftText, FontSize = 12, Width = 16, VerticalAlignment = VerticalAlignment.Center });
            cell.Children.Add(spin);
            row.Children.Add(cell);
            return spin;
        }

        /// <summary>Un curseur du panneau avec sa valeur affichée, lié à une valeur du placement.</summary>
        private Slider ImageSlider(string tag, double minimum, double maximum, string unit, string tooltip,
            Func<SelectedImageInfo, double> read, Action<ImageLayout, double> write, Panel host)
        {
            var slider = new Slider { Minimum = minimum, Maximum = maximum, Tag = tag, VerticalAlignment = VerticalAlignment.Center, [ToolTip.TipProperty] = tooltip };
            var value = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, Width = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            slider.ValueChanged += delegate
            {
                value.Text = Math.Round(slider.Value).ToString(CultureInfo.CurrentCulture) + unit;
                EditImage(delegate(ImageLayout layout) { write(layout, slider.Value); }, tag);
            };
            _imageRefreshers.Add(delegate(SelectedImageInfo info)
            {
                var now = Math.Max(minimum, Math.Min(maximum, read(info)));
                if (Math.Abs(slider.Value - now) > 0.01) slider.Value = now;
                value.Text = Math.Round(now).ToString(CultureInfo.CurrentCulture) + unit;
            });
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(slider);
            host.Children.Add(row);
            return slider;
        }

        private ToggleButton ImageToggle(string tag, string label, string tooltip, Func<SelectedImageInfo, bool> read, Action<bool> apply)
        {
            var toggle = Buttons.TextToggle(label, tooltip, Buttons.Bar);
            toggle.Tag = tag;
            toggle.Margin = new Thickness(0, 0, 6, 6);
            toggle.Click += delegate { if (!_imageSyncing) apply(toggle.IsChecked == true); };
            _imageRefreshers.Add(delegate(SelectedImageInfo info) { toggle.IsChecked = read(info); });
            return toggle;
        }

        // ============================================================ le panneau

        /// <summary>LE PANNEAU D'UN BLOC DE TEXTE (lot D, 05/12) : son genre et son
        /// texte. Sa place et sa largeur se règlent sur la page, comme pour une image.</summary>
        private StackPanel BuildTextBlockPanel(SelectedImageInfo info)
        {
            var panel = new StackPanel { Margin = new Thickness(14), Tag = "image-panel" };
            panel.Children.Add(new TextBlock { Text = "Bloc de texte", Foreground = Chrome.Ink, FontSize = 15, FontWeight = FontWeight.SemiBold });
            panel.Children.Add(new TextBlock
            {
                Text = "Sélectionné dans l'écrit — il se glisse et se tire sur la page comme une image, dans tous les sens ; sa hauteur suit son texte tant qu'on ne la tire pas",
                Foreground = Chrome.SoftText,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 10)
            });
            var fields = new StackPanel { IsEnabled = !info.ReadOnly };
            fields.Children.Add(InspectorLabel("Genre", 0));
            var names = new List<string>();
            foreach (var kind in TextBlocks.Kinds) names.Add(TextBlocks.KindName(kind));
            fields.Children.Add(ImageChoice("image-block-kind",
                "Exergue : une phrase en grand, en italique, entre deux filets. Encadré : un texte sur un fond, son premier paragraphe en titre. Chapô : quelques lignes en gras qui annoncent le texte",
                names.ToArray(), TextBlocks.Kinds,
                delegate(ImageLayout layout) { return layout.ActiveBlockKind; },
                delegate(ImageLayout layout, string value) { layout.BlockKind = value; }));
            fields.Children.Add(InspectorLabel("Texte", 10));
            var text = ImageText("image-block-text", "Le texte du bloc — Entrée commence un nouveau paragraphe", true,
                delegate(ImageLayout layout) { return layout.Text; }, delegate(ImageLayout layout, string value) { layout.Text = value; });
            text.AcceptsReturn = true;
            text.MinHeight = 140;
            text.VerticalContentAlignment = VerticalAlignment.Top;
            fields.Children.Add(text);
            // La hauteur (06/12, Rémi) : elle suit le texte, ou reste celle qu'on a tirée à la main.
            fields.Children.Add(InspectorLabel("Hauteur", 10));
            var shownHeight = info.HeightPx;
            fields.Children.Add(ImageChoice("image-block-height",
                "Suit le texte : le bloc grandit et rétrécit avec lui. Fixée : il garde la hauteur que vous lui tirez par ses poignées, quel que soit son texte — un repère rouge signale un texte qui n'y tient pas",
                new[] { "Suit le texte", "Fixée" }, new[] { null, "fixed" },
                delegate(ImageLayout layout) { return layout.BlockHeight > 0 ? "fixed" : null; },
                delegate(ImageLayout layout, string value)
                {
                    if (value == null) layout.BlockHeight = 0;
                    else if (layout.BlockHeight <= 0) layout.BlockHeight = Math.Max(24, shownHeight);
                }));
            if (info.Columns > 1)
            {
                fields.Children.Add(InspectorLabel("Largeur dans les colonnes", 10));
                var spanLabels = new List<string> { "Sa colonne" };
                var spanValues = new List<string> { null };
                for (var n = 2; n < info.Columns; n++) { spanLabels.Add(n + " colonnes"); spanValues.Add(n.ToString()); }
                spanLabels.Add("Toute la largeur");
                spanValues.Add(PageSetup.MaxColumns.ToString());
                var columns = info.Columns;
                fields.Children.Add(ImageChoice("image-span",
                    "Sur combien de colonnes le bloc s'étend : un titre, un chapô ou un exergue en travers des colonnes",
                    spanLabels.ToArray(), spanValues.ToArray(),
                    delegate(ImageLayout layout)
                    {
                        var active = layout.ActiveSpan;
                        return active <= 1 ? null : active >= columns ? PageSetup.MaxColumns.ToString() : active.ToString();
                    },
                    delegate(ImageLayout layout, string value) { layout.ColumnSpan = value == null ? 0 : int.Parse(value); layout.Width = 0; }));
            }
            panel.Children.Add(fields);
            panel.Children.Add(new TextBlock
            {
                Text = "Le ruban Image l'aligne et choisit si le texte courant passe au-dessus et en dessous, ou de part et d'autre. "
                    + "Hors du PDF et de l'impression (Word, EPUB, Markdown…), son texte rejoint le paragraphe où il est ancré.",
                Foreground = Chrome.SoftText,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 0)
            });
            return panel;
        }

        private StackPanel BuildImagePanel(SelectedImageInfo info)
        {
            if (info.Run != null && info.Run.IsTextBlock) return BuildTextBlockPanel(info);
            var framed = info.Layout.Framed;
            var panel = new StackPanel { Margin = new Thickness(14), Tag = "image-panel" };
            panel.Children.Add(new TextBlock
            {
                Text = "Image",
                Foreground = Chrome.Ink,
                FontSize = 15,
                FontWeight = FontWeight.SemiBold
            });
            panel.Children.Add(new TextBlock
            {
                Text = "Sélectionnée dans l'écrit — un clic ailleurs sur la page rend l'onglet d'avant",
                Foreground = Chrome.SoftText,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 10)
            });

            // — Les deux modes.
            var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var simple = Buttons.TextToggle("Simple", "L'image telle quelle : on la pose, on la tire, c'est tout", Buttons.Bar);
            var frame = Buttons.TextToggle("Cadre", "Mode avancé : le cadre et son contenu sont deux choses — rognage qui se reprend, rotation, miroir, bordure, ombre, habillage au millimètre. Repasser en simple ne perd pas ces réglages : ils dorment", Buttons.Bar);
            simple.Tag = "image-mode-simple";
            frame.Tag = "image-mode-frame";
            simple.IsChecked = !framed;
            frame.IsChecked = framed;
            simple.Margin = new Thickness(0, 0, 6, 0);
            simple.Click += delegate { simple.IsChecked = !_imagePanelFramed; SetImageFramed(false); };
            frame.Click += delegate { frame.IsChecked = _imagePanelFramed; SetImageFramed(true); };
            modes.Children.Add(simple);
            modes.Children.Add(frame);
            modes.IsEnabled = !info.ReadOnly;
            panel.Children.Add(modes);

            panel.Children.Add(InspectorLabel("Nom", 0));
            var name = new TextBox
            {
                Text = info.Name ?? "",
                Tag = "image-name",
                [ToolTip.TipProperty] = "Le nom de l'image (celui du fichier importé) — modifiable"
            };
            name.TextChanged += delegate { if (!_imageSyncing) { _editor.RenameSelectedImage(name.Text); MarkDirty(); } };
            panel.Children.Add(name);

            panel.Children.Add(InspectorLabel(framed ? "Taille du cadre" : "Taille affichée", 10));
            var size = InspectorValue("");
            panel.Children.Add(size);
            _imageRefreshers.Add(delegate(SelectedImageInfo now) { size.Text = SizeLabel(now); });
            if (info.PixelWidth > 0)
            {
                panel.Children.Add(InspectorLabel("Pixels", 10));
                panel.Children.Add(InspectorValue(info.PixelWidth + " × " + info.PixelHeight + " px"));
            }

            // — La résolution à l'impression (lot A).
            panel.Children.Add(InspectorLabel("Résolution à l'impression", 10));
            var ppiValue = InspectorValue("");
            ppiValue.Tag = "image-ppi";
            panel.Children.Add(ppiValue);
            var ppiHint = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            panel.Children.Add(ppiHint);
            var ppiFit = Buttons.IconText("printer-bold", "Ramener à 300 ppp",
                "Réduit l'image à la plus grande taille que ses pixels permettent d'imprimer à 300 ppp, le standard d'impression",
                Buttons.Bar, Buttons.Look.Outline);
            ppiFit.Margin = new Thickness(0, 8, 0, 0);
            ppiFit.HorizontalAlignment = HorizontalAlignment.Left;
            ppiFit.Click += delegate { if (_editor.FitSelectedImageToPrint()) MarkDirty(); };
            panel.Children.Add(ppiFit);
            _imageRefreshers.Add(delegate(SelectedImageInfo now) { RefreshImagePpi(now, ppiValue, ppiHint, ppiFit); });

            // — Texte en COLONNES (lot D, 05/12) : la largeur de l'image se compte en
            //   colonnes, image simple ou cadre. Rien ne s'affiche à une colonne.
            if (info.Columns > 1)
            {
                panel.Children.Add(InspectorLabel("Largeur dans les colonnes", 10));
                var spanLabels = new List<string> { "Sa colonne" };
                var spanValues = new List<string> { null };
                for (var n = 2; n < info.Columns; n++) { spanLabels.Add(n + " colonnes"); spanValues.Add(n.ToString()); }
                spanLabels.Add("Toute la largeur");
                spanValues.Add(PageSetup.MaxColumns.ToString());
                var columns = info.Columns;
                var span = ImageChoice("image-span",
                    "Sur combien de colonnes l'image s'étend. Dans sa colonne, elle ne la dépasse pas ; sur plusieurs, elle part de la colonne où elle est ancrée et le texte des colonnes couvertes la contourne",
                    spanLabels.ToArray(), spanValues.ToArray(),
                    delegate(ImageLayout layout)
                    {
                        var active = layout.ActiveSpan;
                        return active <= 1 ? null : active >= columns ? PageSetup.MaxColumns.ToString() : active.ToString();
                    },
                    delegate(ImageLayout layout, string value) { layout.ColumnSpan = value == null ? 0 : int.Parse(value); });
                span.IsEnabled = !info.ReadOnly;
                panel.Children.Add(span);
            }

            _imageFolds.Clear();
            Panel textsHost = panel;
            if (framed)
            {
                var advanced = new StackPanel { IsEnabled = !info.ReadOnly, Tag = "image-frame-settings" };
                BuildFrameSections(advanced, info);
                panel.Children.Add(advanced);
                textsHost = ImageFold(panel, "texts", "Légende et description");
            }

            // — Légende, crédit, texte alternatif : les deux modes.
            var texts = new StackPanel { IsEnabled = !info.ReadOnly };
            texts.Children.Add(InspectorLabel("Légende", framed ? 4 : 10));
            texts.Children.Add(ImageText("image-caption", "La légende, composée sous l'image, en italique", true,
                delegate(ImageLayout layout) { return layout.Caption; }, delegate(ImageLayout layout, string value) { layout.Caption = value; }));
            texts.Children.Add(InspectorLabel("Crédit", 10));
            texts.Children.Add(ImageText("image-credit", "Le crédit de l'image (photographe, illustratrice, source), sous la légende, calé à droite", false,
                delegate(ImageLayout layout) { return layout.Credit; }, delegate(ImageLayout layout, string value) { layout.Credit = value; }));
            // B3 bis (05/12) : la légende numérotée, et son style.
            var captionRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            captionRow.Children.Add(ImageToggle("image-numbered", "Numéroter",
                "Fait précéder la légende de son numéro de figure — « Figure 3 — … » — compté dans l'ordre du texte, d'un écrit à l'autre du livre. La page « Table des illustrations » (Nouveau › Annexes) les rassemble avec leur page",
                delegate(SelectedImageInfo now) { return now.Layout.Numbered; },
                delegate(bool on) { EditImage(delegate(ImageLayout layout) { layout.Numbered = on; }); }));
            var captionStyle = ImageAction("image-caption-style", "Style des légendes…",
                "Ouvre les styles sur « Légendes d'image » : police, corps, italique, alignement de toutes les légendes du projet",
                delegate
                {
                    if (_project == null) return;
                    if (_project.Styles.Find(StyleSheet.CaptionId).Id != StyleSheet.CaptionId)
                    {
                        _project.Styles.EnsureCaptionStyle();
                        MarkDirty();
                    }
                    OpenStylesDialog();
                });
            captionRow.Children.Add(captionStyle);
            texts.Children.Add(captionRow);
            texts.Children.Add(InspectorLabel("Texte alternatif", 6));
            texts.Children.Add(ImageText("image-alt", "Ce que montre l'image, pour qui ne la voit pas : lu par les lecteurs d'écran, écrit dans l'EPUB et le fichier Word", true,
                delegate(ImageLayout layout) { return layout.Alt; }, delegate(ImageLayout layout, string value) { layout.Alt = value; }));
            textsHost.Children.Add(texts);

            panel.Children.Add(InspectorLabel("Format", 10));
            var format = InspectorValue("");
            panel.Children.Add(format);
            _imageRefreshers.Add(delegate(SelectedImageInfo now)
            {
                var label = FormatLabel(now.Extension);
                var weight = Weight(now.Bytes);
                format.Text = weight.Length > 0 ? label + " — " + weight : label;
            });

            // — Ses couleurs (A8 et A9, 06/12) : rien à dire d'une image en sRVB ; un profil ou des encres d'origine se disent.
            var colorsLabel = InspectorLabel("Couleurs", 10);
            var colors = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap, Tag = "image-colors" };
            panel.Children.Add(colorsLabel);
            panel.Children.Add(colors);
            byte[] colorsOf = null;
            _imageRefreshers.Add(delegate(SelectedImageInfo now)
            {
                if (ReferenceEquals(colorsOf, now.Bytes) && colors.Text != null) return; // le profil ne se relit pas à chaque geste
                colorsOf = now.Bytes;
                colors.Text = ImageColorsText(now);
                colors.IsVisible = colorsLabel.IsVisible = colors.Text.Length > 0;
            });

            // — Son fichier lié (lot E, 07/12) : en option, pour reprendre un fichier qui change.
            if (info.Stored != null) BuildImageLinkSection(panel, info);

            var replace = Buttons.IconText("image-square-bold", "Remplacer l'image…",
                "Met une autre image à la place de celle-ci, en gardant son placement, sa légende et son cadre",
                Buttons.Bar, Buttons.Look.Outline);
            replace.Tag = "image-replace";
            replace.Margin = new Thickness(0, 16, 0, 0);
            replace.HorizontalAlignment = HorizontalAlignment.Left;
            replace.IsEnabled = !info.ReadOnly;
            replace.Click += delegate { _editor.ReplaceSelectedImage(); };
            panel.Children.Add(replace);

            var save = Buttons.IconText("file-arrow-down-bold", "Enregistrer l'image…",
                "Enregistre l'image elle-même (son fichier, tel qu'il est gardé dans le projet) dans un fichier",
                Buttons.Bar, Buttons.Look.Outline);
            save.Margin = new Thickness(0, 8, 0, 0);
            save.HorizontalAlignment = HorizontalAlignment.Left;
            save.IsEnabled = info.Bytes != null;
            save.Click += delegate
            {
                var now = _editor.SelectedImageInfo();
                if (now != null) SaveImageToDisk(now);
            };
            panel.Children.Add(save);

            var library = Buttons.IconText("image-square-bold", "Images du projet…",
                "La médiathèque du projet — toutes ses images, où elles servent, leur poids, leur résolution — et le contrôle des images avant l'impression",
                Buttons.Bar, Buttons.Look.Outline);
            library.Tag = "image-library-open";
            library.Margin = new Thickness(0, 8, 0, 0);
            library.HorizontalAlignment = HorizontalAlignment.Left;
            library.Click += delegate { OpenImageLibrary(false); };
            panel.Children.Add(library);
            return panel;
        }

        /// <summary>LE FICHIER LIÉ d'une image (lot E, E3, 07/12) : sans lien, un
        /// seul bouton pour en poser un ; lié, le chemin, l'état du fichier
        /// (à jour, modifié, introuvable) et de quoi le reprendre, le relier
        /// ou retirer le lien. L'image reste dans le projet dans tous les cas.</summary>
        private void BuildImageLinkSection(StackPanel panel, SelectedImageInfo info)
        {
            panel.Children.Add(InspectorLabel("Fichier lié", 10));
            var state = InspectorValue("");
            state.Tag = "image-link-state";
            panel.Children.Add(state);
            var path = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Tag = "image-link-path" };
            panel.Children.Add(path);
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), IsEnabled = !info.ReadOnly };
            var link = ImageAction("image-link", "Lier à un fichier…",
                "Choisit le fichier dont cette image vient : Marabook verra quand il change et proposera de le reprendre, partout où l'image est posée. L'image reste dans le projet",
                delegate { LinkImageToFile(_imagePanelRun == null ? null : _imagePanelRun.ImageId); });
            var update = ImageAction("image-link-update", "Mettre à jour",
                "Reprend le fichier tel qu'il est maintenant, partout où l'image est posée : placements, cadres et légendes sont gardés",
                delegate { UpdateLinkedImages(new[] { _imagePanelRun == null ? null : _imagePanelRun.ImageId }, true); });
            var unlink = ImageAction("image-unlink", "Délier",
                "Retire le lien : l'image reste dans le projet telle qu'elle est, son fichier n'est plus surveillé",
                delegate { UnlinkImage(_imagePanelRun == null ? null : _imagePanelRun.ImageId); });
            row.Children.Add(update);
            row.Children.Add(link);
            row.Children.Add(unlink);
            panel.Children.Add(row);
            ProjectImage shown = null;
            var shownState = -1;
            string shownPath = null;
            _imageRefreshers.Add(delegate(SelectedImageInfo now)
            {
                var stored = now.Stored;
                var linkState = ImageLinks.StateOf(stored);
                var linkPath = stored == null ? null : stored.LinkPath;
                if (ReferenceEquals(shown, stored) && shownState == linkState && shownPath == linkPath) return;
                shown = stored;
                shownState = linkState;
                shownPath = linkPath;
                state.Text = linkState == ImageLinks.None ? "aucun — l'image vit dans le projet" : ImageLinks.StateLabel(linkState).ToLowerInvariant();
                state.Foreground = linkState == ImageLinks.Fresh ? Chrome.Ok : linkState == ImageLinks.Changed ? Chrome.Warn : linkState == ImageLinks.Missing ? Chrome.Danger : Chrome.SoftText;
                path.Text = linkPath ?? "";
                path.IsVisible = linkState != ImageLinks.None;
                update.IsVisible = linkState == ImageLinks.Changed;
                unlink.IsVisible = linkState != ImageLinks.None;
                var label = link.Content as TextBlock;
                var text = linkState == ImageLinks.None ? "Lier à un fichier…" : "Relier…";
                if (label != null) label.Text = text; else link.Content = text;
            });
        }

        /// <summary>Simple ↔ cadre. En entrant dans le cadre, la taille du
        /// moment devient celle du cadre (une image simple peut n'en avoir
        /// aucune d'écrite : elle suit ses pixels).</summary>
        private void SetImageFramed(bool framed)
        {
            var info = _editor == null ? null : _editor.SelectedImageInfo();
            if (info == null || info.Layout.Framed == framed) return;
            EditImage(delegate(ImageLayout layout)
            {
                if (framed && (layout.Width <= 0 || layout.Height <= 0))
                {
                    layout.Width = info.WidthPx;
                    layout.Height = info.HeightPx;
                }
                layout.SetFramed(framed, info.PixelWidth, info.PixelHeight);
            });
        }

        /// <summary>Les sections du mode cadre.</summary>
        private void BuildFrameSections(StackPanel host, SelectedImageInfo info)
        {
            // Chaque section est un DÉPLIANT (05/12) : « panel » est le corps de la section en cours.
            // ---------------------------------------------------- le cadre
            var panel = ImageFold(host, "frame", "Cadre");
            panel.Children.Add(InspectorLabel("Position et taille, en mm", 2));
            var place = new WrapPanel();
            ImageSpin("image-x", "X", -500, 2000, 0.5, "Du bord gauche de la zone de texte au bord gauche du cadre, en mm",
                delegate(SelectedImageInfo now) { return Mm(now.X); }, delegate(ImageLayout layout, double value) { layout.X = Px(value); }, place);
            ImageSpin("image-y", "Y", -500, 2000, 0.5, "Du haut de la zone de texte au haut du cadre, en mm — le régler détache l'image de sa ligne",
                delegate(SelectedImageInfo now) { return Mm(now.Y); }, delegate(ImageLayout layout, double value) { layout.Y = Px(value); }, place);
            ImageSpin("image-w", "L", 4, 2000, 0.5, "La largeur du cadre, en mm",
                delegate(SelectedImageInfo now) { return Mm(now.WidthPx); }, delegate(ImageLayout layout, double value) { layout.Width = Math.Max(ImageLayout.MinSizePx, Px(value)); if (layout.Height <= 0) layout.Height = info.HeightPx; }, place);
            ImageSpin("image-h", "H", 4, 2000, 0.5, "La hauteur du cadre, en mm",
                delegate(SelectedImageInfo now) { return Mm(now.HeightPx); }, delegate(ImageLayout layout, double value) { layout.Height = Math.Max(ImageLayout.MinSizePx, Px(value)); if (layout.Width <= 0) layout.Width = info.WidthPx; }, place);
            panel.Children.Add(place);
            var turn = new WrapPanel();
            ImageSpin("image-rotation", "°", -180, 180, 1, "La rotation du cadre autour de son centre, en degrés (sens des aiguilles d'une montre)",
                delegate(SelectedImageInfo now) { return now.Layout.Rotation; }, delegate(ImageLayout layout, double value) { layout.Rotation = ImageFrame.Normalize(value); }, turn);
            panel.Children.Add(turn);
            var lockRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            lockRow.Children.Add(ImageToggle("image-lock", "Verrouiller", "L'image ne se glisse plus, ne se redimensionne plus et ne s'efface plus sur la page — ses réglages restent ouverts ici",
                delegate(SelectedImageInfo now) { return now.Layout.Locked; },
                delegate(bool on) { EditImage(delegate(ImageLayout layout) { layout.Locked = on; }); }));
            panel.Children.Add(lockRow);

            // ---------------------------------------------------- le contenu
            panel = ImageFold(host, "content", "Contenu du cadre");
            panel.Children.Add(InspectorLabel("Ajustement", 2));
            var fit = new WrapPanel();
            fit.Children.Add(ImageToggle("image-fit-fill", "Remplir", "L'image remplit tout le cadre : ce qui dépasse est rogné (rien n'est perdu, le rognage se reprend)",
                delegate(SelectedImageInfo now) { return now.Layout.Fit != ImageLayout.FitWhole; },
                delegate(bool on) { EditImage(delegate(ImageLayout layout) { layout.Fit = ImageLayout.FitFill; }); RefreshInspectorImageSize(); }));
            fit.Children.Add(ImageToggle("image-fit-whole", "Adapter", "L'image tient entière dans le cadre, quitte à laisser du vide sur deux côtés",
                delegate(SelectedImageInfo now) { return now.Layout.Fit == ImageLayout.FitWhole; },
                delegate(bool on) { EditImage(delegate(ImageLayout layout) { layout.Fit = ImageLayout.FitWhole; }); RefreshInspectorImageSize(); }));
            panel.Children.Add(fit);
            panel.Children.Add(InspectorLabel("Grossissement", 4));
            ImageSlider("image-zoom", 100, 400, " %", "Grossit l'image dans son cadre, qui garde sa taille",
                delegate(SelectedImageInfo now) { return now.Layout.Zoom * 100; }, delegate(ImageLayout layout, double value) { layout.Zoom = Math.Max(1, value / 100); }, panel);
            var crop = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            // (les bascules portent déjà leur marge basse)
            var cropToggle = ImageToggle("image-crop", "Recadrer", "Glissez l'image DANS son cadre pour choisir ce qu'il montre (le cadre ne bouge pas). Un double-clic sur l'image fait la même bascule",
                delegate(SelectedImageInfo now) { return now.ContentMode; },
                delegate(bool on) { _editor.ImageContentMode = on; });
            crop.Children.Add(cropToggle);
            var center = Buttons.Text("Recentrer", "Remet l'image au centre de son cadre, sans grossissement", Buttons.Bar, Buttons.Look.Outline);
            center.Tag = "image-recenter";
            center.Margin = new Thickness(0, 0, 6, 6);
            center.Click += delegate { EditImage(delegate(ImageLayout layout) { layout.PanX = 0.5; layout.PanY = 0.5; layout.Zoom = 1; }); };
            crop.Children.Add(center);
            var match = Buttons.Text("Cadre à l'image", "Donne au cadre les proportions de l'image : plus rien n'est rogné", Buttons.Bar, Buttons.Look.Outline);
            match.Tag = "image-frame-to-content";
            match.Margin = new Thickness(0, 0, 6, 6);
            match.Click += delegate
            {
                var now = _editor.SelectedImageInfo();
                if (now == null || now.PixelWidth <= 0) return;
                EditImage(delegate(ImageLayout layout)
                {
                    layout.Height = now.WidthPx * now.PixelHeight / now.PixelWidth;
                    layout.Width = now.WidthPx;
                    layout.PanX = 0.5; layout.PanY = 0.5; layout.Zoom = 1;
                });
            };
            crop.Children.Add(match);
            panel.Children.Add(crop);
            panel.Children.Add(InspectorLabel("Miroir", 2));
            var flips = new WrapPanel();
            flips.Children.Add(ImageToggle("image-flip-h", "Gauche ↔ droite", "Retourne l'image de gauche à droite",
                delegate(SelectedImageInfo now) { return now.Layout.FlipH; },
                delegate(bool on) { EditImage(delegate(ImageLayout layout) { layout.FlipH = on; }); }));
            flips.Children.Add(ImageToggle("image-flip-v", "Haut ↕ bas", "Retourne l'image de haut en bas",
                delegate(SelectedImageInfo now) { return now.Layout.FlipV; },
                delegate(bool on) { EditImage(delegate(ImageLayout layout) { layout.FlipV = on; }); }));
            panel.Children.Add(flips);

            // ---------------------------------------------------- la place dans la page (lot C)
            panel = ImageFold(host, "place", "Placement dans la page");
            BuildPlacementSection(panel, info);

            // ---------------------------------------------------- l'habillage
            panel = ImageFold(host, "wrap", "Habillage");
            var wraps = new[] { ImageLayout.WrapExclude, ImageLayout.WrapAround, ImageLayout.WrapContour, ImageLayout.WrapBehind, ImageLayout.WrapFront };
            var wrap = new ComboBox
            {
                Tag = "image-wrap",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 2, 0, 0),
                ItemsSource = new[] { "Texte au-dessus et en dessous", "Texte de part et d'autre", "Texte au contour de l'image", "Derrière le texte", "Devant le texte" },
                [ToolTip.TipProperty] = "Comment le texte se tient autour du cadre. Au contour : il suit le tracé d'une image détourée (un PNG à fond transparent), ligne par ligne. Derrière ou devant : le texte ne s'écarte pas, il passe sur l'image ou dessous"
            };
            wrap.SelectionChanged += delegate
            {
                if (_imageSyncing || wrap.SelectedIndex < 0) return;
                _editor.SetSelectedImageWrap(wraps[wrap.SelectedIndex]);
                MarkDirty();
            };
            _imageRefreshers.Add(delegate(SelectedImageInfo now) { wrap.SelectedIndex = Math.Max(0, Array.IndexOf(wraps, now.Layout.ActiveWrap)); });
            panel.Children.Add(wrap);
            panel.Children.Add(InspectorLabel("Marges autour du cadre, en mm", 10));
            var gaps = new WrapPanel();
            var usual = Print.CompositionEngine.ImageGapPx;
            ImageSpin("image-gap-left", "G", 0, 60, 0.5, "L'air laissé à gauche du cadre",
                delegate(SelectedImageInfo now) { return Mm(now.Layout.GapOf(0, usual)); }, delegate(ImageLayout layout, double value) { layout.GapLeft = Px(value); }, gaps);
            ImageSpin("image-gap-right", "D", 0, 60, 0.5, "L'air laissé à droite du cadre",
                delegate(SelectedImageInfo now) { return Mm(now.Layout.GapOf(2, usual)); }, delegate(ImageLayout layout, double value) { layout.GapRight = Px(value); }, gaps);
            ImageSpin("image-gap-top", "H", 0, 60, 0.5, "L'air laissé au-dessus du cadre",
                delegate(SelectedImageInfo now) { return Mm(now.Layout.GapOf(1, usual)); }, delegate(ImageLayout layout, double value) { layout.GapTop = Px(value); }, gaps);
            ImageSpin("image-gap-bottom", "B", 0, 60, 0.5, "L'air laissé sous le cadre (sous sa légende, s'il en a une)",
                delegate(SelectedImageInfo now) { return Mm(now.Layout.GapOf(3, usual)); }, delegate(ImageLayout layout, double value) { layout.GapBottom = Px(value); }, gaps);
            panel.Children.Add(gaps);

            // ---------------------------------------------------- l'apparence
            panel = ImageFold(host, "look", "Apparence");
            var look = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            ImageSpin("image-border", "▭", 0, 40, 0.25, "L'épaisseur de la bordure, en points (0 = pas de bordure)",
                delegate(SelectedImageInfo now) { return now.Layout.BorderWidth / PxPerPt; }, delegate(ImageLayout layout, double value) { layout.BorderWidth = Math.Max(0, value * PxPerPt); }, look);
            ImageSpin("image-corner", "◜", 0, 200, 0.5, "Le rayon des coins arrondis, en mm (0 = coins droits)",
                delegate(SelectedImageInfo now) { return Mm(now.Layout.Corner); }, delegate(ImageLayout layout, double value) { layout.Corner = Math.Max(0, Px(value)); }, look);
            panel.Children.Add(look);
            panel.Children.Add(InspectorLabel("Couleur de la bordure", 4));
            var swatches = new WrapPanel { Tag = "image-border-color" };
            Action fillSwatches = null;
            string shownColor = "\u0000";
            fillSwatches = delegate
            {
                var now = _editor == null ? null : _editor.SelectedImageInfo();
                var current = now == null || string.IsNullOrEmpty(now.Layout.BorderColor) ? ImageFrame.DefaultBorderColor : now.Layout.BorderColor;
                shownColor = current;
                ColorMenus.FillSwatches(swatches, this, _project, current, false, null, delegate(string hex)
                {
                    EditImage(delegate(ImageLayout layout) { layout.BorderColor = hex; if (layout.BorderWidth <= 0) layout.BorderWidth = PxPerPt; });
                    fillSwatches();
                });
            };
            _imageRefreshers.Add(delegate(SelectedImageInfo now)
            {
                var current = string.IsNullOrEmpty(now.Layout.BorderColor) ? ImageFrame.DefaultBorderColor : now.Layout.BorderColor;
                if (current != shownColor) fillSwatches();
            });
            panel.Children.Add(swatches);
            panel.Children.Add(InspectorLabel("Ombre portée", 10));
            ImageSlider("image-shadow", 0, 100, " %", "La force de l'ombre portée (0 = pas d'ombre). Sous une image détourée, l'ombre et la bordure suivent son tracé, pas le cadre",
                delegate(SelectedImageInfo now) { return now.Layout.Shadow * 100; }, delegate(ImageLayout layout, double value) { layout.Shadow = Math.Max(0, Math.Min(1, value / 100)); }, panel);
            panel.Children.Add(InspectorLabel("Opacité", 8));
            ImageSlider("image-opacity", 5, 100, " %", "L'opacité de l'image : à 100 % elle est pleine, en dessous le papier se voit au travers",
                delegate(SelectedImageInfo now) { return now.Layout.Opacity * 100; }, delegate(ImageLayout layout, double value) { layout.Opacity = Math.Max(0.05, Math.Min(1, value / 100)); }, panel);

            // ---------------------------------------------------- les retouches (lot E, 07/12)
            if (info.Run == null || !info.Run.IsImageSlot)
            {
                panel = ImageFold(host, "retouch", "Retouches");
                panel.Children.Add(new TextBlock
                {
                    Text = "Sans toucher au fichier : l'image du projet reste celle d'origine, ces réglages se reprennent à tout moment.",
                    Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                });
                panel.Children.Add(InspectorLabel("Luminosité", 8));
                ImageSlider("image-brightness", -100, 100, "", "Éclaircit (vers la droite) ou assombrit l'image, à l'écran comme dans le PDF",
                    delegate(SelectedImageInfo now) { return now.Layout.Brightness; }, delegate(ImageLayout layout, double value) { layout.Brightness = Math.Round(ImageRetouch.Clamp(value)); }, panel);
                panel.Children.Add(InspectorLabel("Contraste", 8));
                ImageSlider("image-contrast", -100, 100, "", "Creuse (vers la droite) ou adoucit l'écart entre les clairs et les sombres",
                    delegate(SelectedImageInfo now) { return now.Layout.Contrast; }, delegate(ImageLayout layout, double value) { layout.Contrast = Math.Round(ImageRetouch.Clamp(value)); }, panel);
                var tones = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                tones.Children.Add(ImageToggle("image-gray", "Niveaux de gris",
                    "Montre et imprime l'image en noir et blanc. Dans un PDF pour l'imprimeur, elle part sur le noir seul",
                    delegate(SelectedImageInfo now) { return now.Layout.Gray; },
                    delegate(bool on) { EditImage(delegate(ImageLayout layout) { layout.Gray = on; }); }));
                var reset = ImageAction("image-retouch-reset", "Réinitialiser", "Retire les retouches : l'image revient telle qu'elle est dans le projet",
                    delegate { EditImage(delegate(ImageLayout layout) { layout.Brightness = 0; layout.Contrast = 0; layout.Gray = false; }); });
                tones.Children.Add(reset);
                panel.Children.Add(tones);
                _imageRefreshers.Add(delegate(SelectedImageInfo now) { reset.IsEnabled = ImageRetouch.Of(now.Layout) != null; });
            }
        }

        /// <summary>LE PLACEMENT DANS LA PAGE (lot C, 05/12) : hors-texte (seule
        /// sur sa page, pleine page à fond perdu, double page), ancrages qui
        /// tiennent — vertical, et horizontal en miroir selon le folio —,
        /// placement libre et fond perdu, alignement et répartition.</summary>
        private void BuildPlacementSection(StackPanel panel, SelectedImageInfo info)
        {
            panel.Children.Add(InspectorLabel("Hors-texte", 2));
            panel.Children.Add(ImageChoice("image-plate",
                "Donne à l'image une page à elle, sans en-tête ni numéro, juste après la page où elle est ancrée. Pleine page : elle couvre la page jusqu'au fond perdu. Double page : elle couvre deux pages en vis-à-vis, et attend pour cela la prochaine page de gauche",
                new[] { "Dans le texte", "Seule sur sa page, dans les marges", "Pleine page, à fond perdu", "Double page" },
                new[] { null, ImageLayout.PlateArea, ImageLayout.PlatePage, ImageLayout.PlateSpread },
                delegate(ImageLayout layout) { return layout.ActivePlate; },
                delegate(ImageLayout layout, string value) { layout.Plate = value; }));

            panel.Children.Add(InspectorLabel("Ancrage vertical", 10));
            panel.Children.Add(ImageChoice("image-pin-v",
                "Où l'image se tient dans la hauteur de sa page, quoi que devienne le texte. Dans la ligne : elle est un caractère de sa ligne, posée sur la ligne de base",
                new[] { "Libre", "En haut de la page", "En bas de la page", "Dans la ligne" },
                new[] { null, ImageLayout.PinTop, ImageLayout.PinBottom, ImageLayout.PinLine },
                delegate(ImageLayout layout) { return layout.ActivePinV; },
                delegate(ImageLayout layout, string value) { layout.PinV = value; }));

            panel.Children.Add(InspectorLabel("Ancrage horizontal", 10));
            panel.Children.Add(ImageChoice("image-pin-h",
                "Où l'image se tient dans la largeur de sa page, EN MIROIR : le bord extérieur est à droite sur une page de droite, à gauche sur une page de gauche — l'image change de côté toute seule si sa page change",
                new[] { "Libre", "Bord extérieur", "Bord intérieur (reliure)", "Dans la marge extérieure" },
                new[] { null, ImageLayout.PinOuter, ImageLayout.PinInner, ImageLayout.PinMargin },
                delegate(ImageLayout layout) { return layout.ActivePinH; },
                delegate(ImageLayout layout, string value) { layout.PinH = value; }));

            panel.Children.Add(InspectorLabel("Fond perdu", 10));
            var bleedRow = new WrapPanel();
            bleedRow.Children.Add(ImageToggle("image-free", "Libre dans la page",
                "L'image peut sortir de la zone de texte, jusqu'au bord de la page — et le dépasser de 5 mm : c'est le fond perdu, que l'imprimeur coupe",
                delegate(SelectedImageInfo now) { return now.Layout.Free; },
                delegate(bool on) { EditImage(delegate(ImageLayout layout) { layout.Free = on; }); }));
            panel.Children.Add(bleedRow);
            var bleedSides = new WrapPanel();
            var sideNames = new[] { "← Gauche", "↑ Haut", "→ Droite", "↓ Bas" };
            var sideTags = new[] { "image-bleed-left", "image-bleed-top", "image-bleed-right", "image-bleed-bottom" };
            for (var s = 0; s < 4; s++)
            {
                var side = s;
                bleedSides.Children.Add(ImageAction(sideTags[s], sideNames[s],
                    "Étire ce côté du cadre jusqu'au fond perdu, 5 mm au-delà du bord de la page : l'image ira jusqu'à la coupe, sans liseré blanc",
                    delegate { BleedImageSide(side); }));
            }
            panel.Children.Add(bleedSides);

            var alignLabel = InspectorLabel("Aligner", 6);
            panel.Children.Add(alignLabel);
            var alignRow = new WrapPanel();
            var edges = new[] { "left", "center", "right", "top", "middle", "bottom" };
            var edgeNames = new[] { "Gauche", "Centre", "Droite", "Haut", "Milieu", "Bas" };
            for (var e = 0; e < edges.Length; e++)
            {
                var edge = edges[e];
                alignRow.Children.Add(ImageAction("image-align-" + edge, edgeNames[e],
                    "Aligne l'image sur la zone de texte (sur la page en placement libre). Avec plusieurs images sélectionnées — Ctrl + clic sur la page — elles s'alignent entre elles",
                    delegate { if (_editor.AlignImages(edge)) MarkDirty(); }));
            }
            panel.Children.Add(alignRow);
            var spreadRow = new WrapPanel();
            var across = ImageAction("image-distribute-h", "Répartir ↔",
                "Donne des intervalles égaux, en largeur, à trois images sélectionnées ou plus (Ctrl + clic) : les deux du bout ne bougent pas",
                delegate { if (_editor.DistributeImages(true)) MarkDirty(); });
            var down = ImageAction("image-distribute-v", "Répartir ↕",
                "Donne des intervalles égaux, en hauteur, à trois images sélectionnées ou plus (Ctrl + clic) : les deux du bout ne bougent pas",
                delegate { if (_editor.DistributeImages(false)) MarkDirty(); });
            spreadRow.Children.Add(across);
            spreadRow.Children.Add(down);
            panel.Children.Add(spreadRow);
            // LA MOSAÏQUE (lot D, 05/12) : les images sélectionnées, rangées d'un geste.
            var mosaicLabel = InspectorLabel("Mosaïque", 10);
            panel.Children.Add(mosaicLabel);
            var mosaicRow = new WrapPanel();
            var mosaicRows = ImageAction("image-mosaic-rows", "En rangées",
                "Range les images sélectionnées (Ctrl + clic) en rangées qui remplissent leur largeur commune : chacune garde ses proportions, rien n'est rogné",
                delegate { if (_editor.ArrangeMosaic(ImageMosaic.Rows)) MarkDirty(); });
            var mosaicGrid = ImageAction("image-mosaic-grid", "En grille",
                "Range les images sélectionnées (Ctrl + clic) en cases égales qu'elles remplissent : elles deviennent des cadres, leur surplus est rogné — le rognage se reprend image par image",
                delegate { if (_editor.ArrangeMosaic(ImageMosaic.Grid)) MarkDirty(); });
            mosaicRow.Children.Add(mosaicRows);
            mosaicRow.Children.Add(mosaicGrid);
            panel.Children.Add(mosaicRow);
            _imageRefreshers.Add(delegate(SelectedImageInfo now)
            {
                alignLabel.Text = now.Count > 1 ? "Aligner les " + now.Count + " images entre elles" : "Aligner";
                across.IsEnabled = now.Count >= 3;
                down.IsEnabled = now.Count >= 3;
                mosaicRows.IsEnabled = now.Count >= 2;
                mosaicGrid.IsEnabled = now.Count >= 2;
            });
        }

        /// <summary>Étire un côté du cadre (0 gauche, 1 haut, 2 droite, 3 bas)
        /// jusqu'au fond perdu : le côté opposé ne bouge pas, l'image devient
        /// libre dans la page et quitte l'ancrage de cet axe.</summary>
        private void BleedImageSide(int side)
        {
            var now = _editor == null ? null : _editor.SelectedImageInfo();
            if (now == null || now.PageWidthPx <= 0) return;
            var bleed = ImageLayout.BleedPx;
            var x0 = now.AreaLeft + now.X;
            var y0 = now.AreaTop + now.Y;
            var x1 = x0 + now.WidthPx;
            var y1 = y0 + now.HeightPx;
            if (side == 0) x0 = -bleed;
            else if (side == 1) y0 = -bleed;
            else if (side == 2) x1 = now.PageWidthPx + bleed;
            else y1 = now.PageHeightPx + bleed;
            EditImage(delegate(ImageLayout layout)
            {
                layout.Free = true;
                layout.Plate = null;
                if (side == 0 || side == 2) layout.PinH = null;
                else layout.PinV = null;
                layout.Width = Math.Max(ImageLayout.MinSizePx, x1 - x0);
                layout.Height = Math.Max(ImageLayout.MinSizePx, y1 - y0);
                layout.X = x0 - now.AreaLeft;
                layout.Y = y0 - now.AreaTop;
            });
        }

        /// <summary>LA RÉSOLUTION À L'IMPRESSION (lot A des images, 05/12) :
        /// les ppp effectifs de l'image à sa taille du moment, leur verdict
        /// face au standard de 300 ppp, la plus grande taille qui le tient, et
        /// le bouton qui y ramène l'image quand elle est en dessous. Pour un
        /// cadre, c'est la taille du CONTENU qui compte.</summary>
        private static void RefreshImagePpi(SelectedImageInfo info, TextBlock value, TextBlock hint, Button fit)
        {
            var ppi = info.Ppi;
            var level = ImageQuality.Level(ppi);
            if (info.IsVector)
            {
                value.Text = "vectorielle — nette à toute taille";
                value.Foreground = Chrome.Ok;
                hint.Text = "Un dessin SVG n'a pas de pixels : le PDF le tire à " + VectorImage.PrintPpi.ToString("0") + NoBreak + "ppp de la taille où il est posé.";
                hint.IsVisible = true;
                fit.IsVisible = false;
                return;
            }
            if (ppi <= 0)
            {
                // Un emplacement vide (lot D) : dire comment le remplir plutôt qu'une résolution « inconnue ».
                var slot = info.Run != null && info.Run.IsImageSlot;
                value.Text = slot ? "emplacement vide" : "inconnue";
                value.Foreground = Chrome.SoftText;
                hint.Text = "Déposez un fichier dessus, double-cliquez-le, ou « Remplacer l'image… » : l'image remplira le cadre. Vide, il ne s'imprime pas.";
                hint.IsVisible = slot;
                fit.IsVisible = false;
                return;
            }
            value.Text = ImageQuality.PpiLabel(ppi) + " — " + ImageQuality.Verdict(ppi);
            value.Foreground = level == ImageQuality.Good ? Chrome.Ok : level == ImageQuality.Under ? Chrome.Warn : Chrome.Danger;
            var maxWidth = ImageQuality.MaxWidthPxAtPrint(info.PixelWidth);
            var maxHeight = info.PixelWidth > 0 ? maxWidth * info.PixelHeight / info.PixelWidth : 0;
            // Insécables : « 3,4 × 2,5 cm » ne se coupe pas en bout de ligne.
            hint.Text = "À 300 ppp, elle s'imprime jusqu'à " + Cm(maxWidth) + NoBreak + "×" + NoBreak + Cm(maxHeight) + NoBreak + "cm.";
            hint.IsVisible = true;
            fit.IsVisible = level != ImageQuality.Good && !info.ReadOnly;
        }

        private static readonly string NoBreak = ((char)0xA0).ToString();

        /// <summary>Ce que le panneau dit des couleurs d'une image (A8 et A9,
        /// 06/12) : "" pour du sRVB sans histoire.</summary>
        internal static string ImageColorsText(SelectedImageInfo info)
        {
            if (info == null || info.Bytes == null) return "";
            if (info.HasPrintOriginal)
                return "TIFF en CMJN : ses encres d'origine sont gardées. Un PDF pour l'imprimeur (CMJN) les écrit telles quelles ; l'écran et les autres exports montrent leur conversion en RVB.";
            var profile = ImageProfile.Label(info.Bytes);
            if (profile.Length == 0) return "";
            var jpeg = ImageHeader.ReadJpeg(info.Bytes);
            if (jpeg != null && jpeg.PdfReady && jpeg.Components == 4) return profile + " — ses encres entrent telles quelles dans le PDF.";
            return profile + (jpeg != null && jpeg.PdfReady
                ? " — dans un PDF en RVB, l'image entre telle quelle et son profil est déclaré ; pour l'imprimeur (CMJN), ses couleurs sont séparées."
                : " — dans le PDF, ses couleurs sont converties : en sRVB, ou en CMJN pour l'imprimeur.");
        }

        private async void SaveImageToDisk(SelectedImageInfo info)
        {
            if (info.Bytes == null) return;
            var extension = string.IsNullOrEmpty(info.Extension) ? ".png" : info.Extension.ToLowerInvariant();
            var suggested = string.IsNullOrEmpty(info.Name) ? "image" + extension : info.Name;
            if (!suggested.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                suggested = System.IO.Path.GetFileNameWithoutExtension(suggested) + extension;
            suggested = Persistence.FileNames.Replace(suggested);
            var dialogPath = await Ui.PickSaveFile(this, "Enregistrer l'image", FormatLabel(extension) + " (*" + extension + ")|*" + extension + "|Tous les fichiers|*.*", suggested);
            if (dialogPath == null) return;
            try
            {
                File.WriteAllBytes(dialogPath, info.Bytes);
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Impossible d'enregistrer l'image :\n" + error.Message,
                    AppName, MessageButtons.OK, MessageIcon.Warning);
            }
        }
    }
}
