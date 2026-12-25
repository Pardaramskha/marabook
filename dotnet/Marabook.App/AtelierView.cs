using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Exchange;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>L'ATELIER (2.0.0, 21/11/2026, Rémi) — le premier élément de la
    /// section OUTILS de la Pile : les outils dont un processus créatif ou
    /// éditorial a besoin, hors du projet ouvert.
    ///
    /// 22/11 (lot 30, Rémi) : plus d'onglets ni de pastilles — l'ACCUEIL de
    /// l'Atelier montre ses boîtes à outils en TUILES, chacune avec l'aperçu
    /// de ce qu'elle contient ; on entre dans une boîte, puis dans un outil,
    /// et « Précédent » (le bouton de la page comme celui de la souris)
    /// remonte d'un cran, jusqu'à l'accueil.
    ///
    /// 24/12 (la Toolbox) : Marabook ne livre plus qu'UNE boîte, WGYC (« Write
    /// Good You Cunt »), pour la langue : le Conjugueur et les liens utiles.
    /// Les autres boîtes viennent des MODULES (AtelierView.Modules.cs) — PDFaah
    /// et ses treize outils PDF sont partis dans le DLC « Toolbox », avec
    /// PDFium. Sans ce DLC, l'accueil le propose par une tuile, « Installer la
    /// Toolbox ».
    /// Un outil qui tient un fichier le RETIRE quand on le quitte ; s'il y a du
    /// travail pas encore enregistré, on est prévenu d'abord (PendingWork).
    /// L'Atelier ne dépend d'aucun projet : il travaille sur des fichiers du
    /// disque, et n'écrit jamais par-dessus celui qu'on lui donne.
    /// ICÔNES PROVISOIRES (notées dans la TO-DO générale) : voir Icon*.</summary>
    public partial class AtelierView : DockPanel
    {
        // Les icônes provisoires, en attendant les dessins de Rémi.
        public const string IconAtelier = "blueprint-bold", IconWgyc = "text-t-bold", IconConjugator = "list-dashes-bold", IconLinks = "magnifying-glass-bold",
            IconToolbox = "gear-six-bold";

        /// <summary>L'accueil de l'Atelier.</summary>
        public const string ToolHome = "";
        // La boîte à outils de Marabook ; les autres viennent des modules.
        public const string BoxWgyc = "wgyc";
        /// <summary>Le module qui porte les outils de fichiers (PDF, textes, images) : la tuile de l'accueil le propose tant qu'il manque.</summary>
        public const string ToolboxModule = "toolbox";
        // Les outils de WGYC.
        public const string ToolConjugator = "conjugueur";

        /// <summary>Un écran de l'Atelier : sa clé, son titre, son icône, ce qu'il fait, sa boîte (null = une boîte, ou l'accueil).</summary>
        internal sealed class Screen
        {
            public string Key, Title, Icon, Text, Box;
            // L'écran d'un module (24/12, AtelierView.Modules.cs) : son sous-titre
            // (une boîte), sa note sous la tuile, celui qui l'apporte.
            public string Subtitle, Note, ModuleId;
            public IToolProvider Provider;
            public ToolInfo Info;
        }

        internal static readonly Screen[] Screens =
        {
            new Screen { Key = BoxWgyc, Title = "WGYC", Icon = IconWgyc, Text = "Write Good You Cunt — la langue française sous la main, pour mieux écrire ou ne pas se planter en le faisant." },

            new Screen { Key = ToolConjugator, Box = BoxWgyc, Title = "Conjugueur", Icon = IconConjugator, Text = "Le tableau d'un verbe, à tous les modes et à tous les temps — à partir de l'infinitif ou d'une forme conjuguée." }
        };

        internal static Screen ScreenOf(string key)
        {
            foreach (var screen in AllScreens()) if (screen.Key == key) return screen;
            return null;
        }

        /// <summary>D'où l'on vient quand on est là : la boîte d'un outil, l'accueil pour une boîte.</summary>
        internal static string ParentOf(string key)
        {
            var screen = ScreenOf(key);
            return screen == null || screen.Box == null ? ToolHome : screen.Box;
        }

        private readonly StackPanel _page;
        private readonly TextBlock _crumb;
        private readonly Button _back;
        private readonly Panel _body;
        private string _tool = ToolHome;

        public AtelierView()
        {
            Skin.Ground(this); // Chrome.WindowBg, ou transparent sur le fond d'un skin
            Tag = "atelier";

            var head = new StackPanel { Margin = new Thickness(28, 20, 28, 0) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Icons.Make(IconAtelier, 22, Chrome.Ink);
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(icon);
            titleRow.Children.Add(new TextBlock { Text = "Atelier", FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(titleRow);
            _intro = new TextBlock { Text = "Les outils d'à côté du texte : ils travaillent sur les fichiers de votre disque, pas sur le projet ouvert, et n'écrivent jamais par-dessus celui qu'on leur donne.", Foreground = Chrome.SoftText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
            head.Children.Add(_intro);
            var crumbRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            _back = Buttons.IconText("arrow-left-bold", "Atelier", "Revenir d'un cran", Buttons.Bar, Buttons.Look.Outline);
            _back.Tag = "atelier-back";
            _back.Focusable = true; // ici, pas de texte à protéger : le bouton s'atteint au clavier (24/12)
            _back.IsVisible = false;
            _back.Click += delegate { Choose(ParentOf(_tool)); };
            crumbRow.Children.Add(_back);
            _crumb = new TextBlock { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 0), Tag = "atelier-crumb" };
            crumbRow.Children.Add(_crumb);
            _crumbRow = crumbRow;
            head.Children.Add(crumbRow);
            head.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 10, 0, 0) });
            SetDock(head, Dock.Top);
            Children.Add(head);

            _page = new StackPanel { Margin = new Thickness(28, 14, 28, 24) };
            var scroll = new ScrollViewer { Content = _page, [ScrollViewer.HorizontalScrollBarVisibilityProperty] = ScrollBarVisibility.Disabled, [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto, Tag = "atelier-scroll" };
            var body = new Panel();
            body.Children.Add(scroll);
            Children.Add(body);
            _body = body;
            _scroll = scroll;
            InstallModuleHost(body);
            Show(ToolHome);
        }

        private readonly ScrollViewer _scroll;
        private readonly TextBlock _intro;
        private readonly Control _crumbRow;

        /// <summary>L'écran montré (« » = l'accueil de l'Atelier).</summary>
        public string Tool { get { return _tool; } }

        /// <summary>Le pont de grammaire, pour le Conjugueur — posé par la coquille.</summary>
        public Func<Marabook.Correction.Grammalecte.GrammalecteBridge> GrammarBridge;

        // ================================================================ aller d'un écran à l'autre

        /// <summary>Un écran choisi À LA MAIN : un pas de plus dans l'historique — « Précédent »
        /// ramène à celui d'avant. Quitter un outil qui tient du travail pas enregistré : on
        /// demande d'abord.</summary>
        internal async void Choose(string tool)
        {
            await ChooseAsync(tool);
        }

        internal async Task<bool> ChooseAsync(string tool)
        {
            var before = _tool;
            if (before == tool) return true;
            // Un écran qui n'existe pas ou plus (l'outil d'un module retiré — 24/12) : on reste.
            if (tool != ToolHome && ScreenOf(tool) == null) return false;
            if (!await ConfirmLeave()) return false;
            Show(tool);
            ScreenSteps.Record(this, delegate { Travel(before); }, delegate { Travel(tool); });
            return true;
        }

        /// <summary>« Précédent » / « Suivant » de la souris : le même garde-fou, sans nouveau pas.</summary>
        private async void Travel(string tool)
        {
            var from = _tool;
            if (from == tool) return;
            // Un pas d'historique vers l'outil d'un module retiré depuis : il mène à l'accueil.
            if (tool != ToolHome && ScreenOf(tool) == null) tool = ToolHome;
            if (from == tool) return;
            if (await ConfirmLeave()) { Show(tool); return; }
            // On reste : le pas que la coquille vient de défaire est remis.
            ScreenSteps.Record(this, delegate { Travel(tool); }, delegate { Travel(from); });
        }

        /// <summary>Vrai si l'on peut quitter l'écran en cours : rien à perdre, ou l'auteur l'accepte.</summary>
        private async Task<bool> ConfirmLeave()
        {
            var pending = PendingWork();
            if (pending == null) return true;
            var answer = await MessageDialog.Show(Ui.OwnerOf(this), LeaveWarningFor(pending) + "\n\nQuitter " + pending + " ?", "Atelier", MessageButtons.YesNo, MessageIcon.Warning);
            return answer == MessageResult.Yes;
        }

        /// <summary>L'avertissement de l'écran en cours : une phrase qui ne suppose rien du genre de fichier.</summary>
        internal string LeaveWarningFor(string tool)
        {
            return "Les fichiers ouverts dans " + tool + " seront retirés, et le travail que vous y avez fait sans l'enregistrer sera perdu.";
        }

        /// <summary>Le nom de l'outil qui tient du travail PAS ENCORE ENREGISTRÉ, ou null.
        /// Seuls les outils des modules tiennent des fichiers (24/12).</summary>
        internal string PendingWork()
        {
            return _moduleTool != null ? ModulePendingWork() : null;
        }

        /// <summary>Retire tout fichier tenu par un outil : les fichiers sont rendus, les écrans vidés.</summary>
        internal void DropWork()
        {
            ReleaseModuleTool();
        }

        /// <summary>La coquille a quitté la page de l'Atelier (un autre élément de la Pile) : le PDF
        /// ouvert est retiré. S'il y avait du travail pas enregistré, on prévient — et l'on peut
        /// revenir, tout est encore là tant qu'on n'a pas répondu.</summary>
        internal async void LeftPage(Action comeBack)
        {
            if (_leaving) return;
            var pending = PendingWork();
            if (pending == null) { if (HoldsFiles()) { DropWork(); Show(_tool); } return; }
            _leaving = true;
            try
            {
                var answer = await MessageDialog.Show(Ui.OwnerOf(this), "Vous avez quitté l'Atelier. " + LeaveWarningFor(pending) + "\n\nRevenir à " + pending + " ?", "Atelier", MessageButtons.YesNo, MessageIcon.Warning);
                if (answer == MessageResult.Yes) { if (comeBack != null) comeBack(); return; }
                DropWork();
                Show(_tool);
            }
            finally { _leaving = false; }
        }

        private bool _leaving;

        private bool HoldsFiles()
        {
            return _moduleTool != null;
        }

        /// <summary>À l'ouverture de la page : l'état des composants a pu changer ailleurs (un import de PDF, les Préférences).</summary>
        public void Refresh() { var screen = ScreenOf(_tool); if (_tool == ToolHome || (screen != null && screen.Box == null)) Show(_tool); }

        private void Show(string tool)
        {
            // Quitter un outil, c'est rendre ses fichiers (22/11).
            if (tool != _tool) DropWork();
            _tool = tool;
            _page.Children.Clear();
            var screen = ScreenOf(tool);
            _back.IsVisible = tool != ToolHome;
            var parent = ScreenOf(ParentOf(tool));
            _back.Content = Icons.Label("arrow-left-bold", parent == null ? "Atelier" : parent.Title, 12, Chrome.Ink);
            ToolTip.SetTip(_back, parent == null ? "Revenir à l'accueil de l'Atelier" : "Revenir aux outils de " + parent.Title);
            // Dans un outil, la présentation de l'Atelier se retire : toute la place est à l'outil.
            _intro.IsVisible = tool == ToolHome;
            _crumbRow.IsVisible = tool != ToolHome;
            _crumb.Margin = new Thickness(tool == ToolHome ? 0 : 12, 0, 0, 0);
            _crumb.Text = screen == null ? "" : string.IsNullOrEmpty(screen.Subtitle) ? screen.Title : screen.Title + " — " + screen.Subtitle;
            // L'outil d'un module (24/12) : gardé s'il est déjà là (un simple
            // rafraîchissement ne le refabrique pas), sinon fabriqué ; il prend
            // toute la place. S'il échoue, la page défilante dit pourquoi.
            var moduleTool = screen != null && screen.Provider != null && screen.Box != null;
            if (!moduleTool) CloseModuleTool();
            else if (_moduleTool == null || _moduleKey != tool) moduleTool = BuildModuleTool(screen);
            _moduleBody.IsVisible = moduleTool;
            _scroll.IsVisible = !moduleTool;
            if (screen != null && screen.Provider != null) { if (screen.Box == null) BuildModuleBox(screen); }
            else if (tool == ToolHome) BuildAtelierHome();
            else if (tool == BoxWgyc) BuildWgyc();
            else if (tool == ToolConjugator) BuildConjugator();
            _scroll.Offset = new Vector(0, 0);
        }

        // ================================================================ l'accueil de l'Atelier : les boîtes, en tuiles

        private void BuildAtelierHome()
        {
            var tiles = new WrapPanel { Margin = new Thickness(0, 4, 0, 0), Tag = "atelier-boxes" };
            foreach (var screen in AllScreens())
                if (screen.Box == null) tiles.Children.Add(BoxTile(screen));
            // Les outils de fichiers vivent dans le DLC « Toolbox » (24/12) : tant
            // qu'il n'est pas là, l'accueil le propose.
            if (!CodeModuleHost.Instance.IsLoaded(ToolboxModule)) tiles.Children.Add(ToolboxTile());
            _page.Children.Add(tiles);
            _page.Children.Add(new TextBlock { Text = "D'autres boîtes à outils viendront.", Foreground = Chrome.FaintText, FontSize = 12, Margin = new Thickness(0, 10, 0, 0) });
        }

        /// <summary>La tuile « Installer la Toolbox » : ce que le DLC apporte, et un bouton
        /// qui ouvre sa page — c'est là qu'on l'installe, comme tout module.</summary>
        private Control ToolboxTile()
        {
            // Le catalogue n'est croisé avec le disque qu'à la demande : ici, donc.
            ModuleStore.Refresh();
            var state = ModuleStore.Find(ToolboxModule);
            var installed = state != null && state.IsInstalled;
            var column = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            var glyph = Icons.Make(IconToolbox, 24, Chrome.SoftText);
            glyph.Margin = new Thickness(0, 0, 10, 0);
            glyph.VerticalAlignment = VerticalAlignment.Center;
            top.Children.Add(glyph);
            top.Children.Add(new TextBlock { Text = "Toolbox", FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            top.Children.Add(new TextBlock { Text = "DLC", FontSize = 12.5, Foreground = Chrome.SoftText, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 3) });
            column.Children.Add(top);
            column.Children.Add(new TextBlock
            {
                Text = installed
                    ? "La Toolbox est installée, mais elle n'est pas chargée. Redémarrez Marabook ; si elle manque encore, sa page dit pourquoi."
                    : "Les outils PDF de l'Atelier (PDFaah : Chop-Chop, scinder, fusionner, signer, compresser, verrouiller, contrôler…) sont dans un module gratuit, la Toolbox. Il s'installe en un clic et se retire quand vous voulez.",
                Foreground = Chrome.SoftText, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12), Tag = "atelier-toolbox-text"
            });
            var open = Buttons.IconText("file-arrow-down-bold", installed ? "Voir la Toolbox" : "Installer la Toolbox", "Ouvre la page de la Toolbox : ce qu'elle contient, et son bouton d'installation", Buttons.Bar, Buttons.Look.Primary);
            open.Tag = "atelier-toolbox-install";
            open.Focusable = true;
            open.HorizontalAlignment = HorizontalAlignment.Left;
            open.Click += delegate
            {
                ModuleStore.Refresh();
                ModuleDialog.Show(Ui.OwnerOf(this), ModuleStore.Find(ToolboxModule));
            };
            column.Children.Add(open);
            return new Border
            {
                Width = 400, MinHeight = 190, Margin = new Thickness(0, 6, 14, 8), Padding = new Thickness(18, 16, 18, 16), CornerRadius = new CornerRadius(10),
                Background = Chrome.CardBg, BorderBrush = Chrome.Border, BorderThickness = new Thickness(1), Child = column, Tag = "atelier-toolbox"
            };
        }

        /// <summary>La largeur d'un nom d'outil dans l'aperçu d'une boîte : deux par ligne dans une tuile de 440
        /// (25/12 — à 168, « Effacer les données cachées » débordait sur son voisin).</summary>
        private const double PreviewLine = 200;

        /// <summary>La tuile d'une boîte : son nom, ce qu'elle fait, et l'APERÇU de ses outils.</summary>
        private Control BoxTile(Screen box)
        {
            var column = new StackPanel();
            // Un WrapPanel (25/12) : un sous-titre trop long pour la tuile passe à la ligne au lieu d'être coupé par son bord.
            var top = new WrapPanel();
            var glyph = Icons.Make(box.Icon, 24, Chrome.AccentStrong);
            glyph.Margin = new Thickness(0, 0, 10, 0);
            glyph.VerticalAlignment = VerticalAlignment.Center;
            top.Children.Add(glyph);
            top.Children.Add(new TextBlock { Text = box.Title, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            // Le sous-titre d'une boîte de module, toujours à côté du titre (24/12).
            if (!string.IsNullOrEmpty(box.Subtitle))
                top.Children.Add(new TextBlock { Text = box.Subtitle, FontSize = 12.5, Foreground = Chrome.SoftText, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 3), Tag = "atelier-box-subtitle" });
            column.Children.Add(top);
            column.Children.Add(new TextBlock { Text = box.Text, Foreground = Chrome.SoftText, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 10) });
            column.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 0, 0, 8) });
            var preview = new WrapPanel { Tag = "atelier-box-preview" };
            foreach (var screen in AllScreens())
            {
                if (screen.Box != box.Key) continue;
                var line = new StackPanel { Orientation = Orientation.Horizontal, Width = PreviewLine, Margin = new Thickness(0, 2, 0, 2) };
                var small = Icons.Make(screen.Icon, 13, Chrome.SoftText);
                small.Margin = new Thickness(0, 0, 6, 0);
                small.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(small);
                line.Children.Add(new TextBlock { Text = screen.Title, Foreground = Chrome.Ink, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, MaxWidth = PreviewLine - 21, TextTrimming = TextTrimming.CharacterEllipsis });
                preview.Children.Add(line);
            }
            if (box.Key == BoxWgyc)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Width = PreviewLine, Margin = new Thickness(0, 2, 0, 2) };
                var small = Icons.Make(IconLinks, 13, Chrome.SoftText);
                small.Margin = new Thickness(0, 0, 6, 0);
                small.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(small);
                line.Children.Add(new TextBlock { Text = "Liens utiles", Foreground = Chrome.Ink, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
                preview.Children.Add(line);
            }
            column.Children.Add(preview);
            var card = new Border
            {
                Width = 440, MinHeight = 190, Margin = new Thickness(0, 6, 14, 8), Padding = new Thickness(18, 16, 18, 16), CornerRadius = new CornerRadius(10),
                Background = Chrome.CardBg, BorderBrush = Chrome.Border, BorderThickness = new Thickness(1), Cursor = new Cursor(StandardCursorType.Hand), Child = column, Tag = "atelier-box:" + box.Key
            };
            card.PointerEntered += delegate { card.BorderBrush = Chrome.Accent; };
            card.PointerExited += delegate { card.BorderBrush = Chrome.Border; };
            var key = box.Key;
            card.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) { if (e.InitialPressMouseButton == MouseButton.Left) Choose(key); };
            Reachable(card, string.IsNullOrEmpty(box.Subtitle) ? box.Title : box.Title + ", " + box.Subtitle, delegate { Choose(key); });
            return card;
        }

        /// <summary>UNE TUILE AU CLAVIER (24/12, les essais de la Toolbox) : elle prend le focus
        /// (Tab), s'ouvre à Entrée ou à la barre d'espace, se cercle quand elle l'a, et porte un
        /// nom pour les lecteurs d'écran. Avant, une tuile ne répondait qu'à la souris.</summary>
        private static void Reachable(Border card, string name, Action open)
        {
            card.Focusable = true;
            Avalonia.Automation.AutomationProperties.SetName(card, name);
            Avalonia.Automation.AutomationProperties.SetControlTypeOverride(card, Avalonia.Automation.Peers.AutomationControlType.Button);
            card.GotFocus += delegate { card.BorderBrush = Chrome.Accent; card.BorderThickness = new Thickness(2); };
            card.LostFocus += delegate { card.BorderBrush = Chrome.Border; card.BorderThickness = new Thickness(1); };
            card.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if ((e.Key != Key.Enter && e.Key != Key.Space) || e.KeyModifiers != KeyModifiers.None) return;
                e.Handled = true;
                open();
            };
        }

        // ================================================================ la tuile d'un outil

        private Control Tile(Screen screen)
        {
            var column = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            var glyph = Icons.Make(screen.Icon, 20, Chrome.AccentStrong);
            glyph.Margin = new Thickness(0, 0, 9, 0);
            glyph.VerticalAlignment = VerticalAlignment.Center;
            top.Children.Add(glyph);
            top.Children.Add(new TextBlock { Text = screen.Title, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            column.Children.Add(top);
            column.Children.Add(new TextBlock { Text = screen.Text, Foreground = Chrome.SoftText, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) });
            if (!string.IsNullOrEmpty(screen.Note)) column.Children.Add(new TextBlock { Text = screen.Note, Foreground = Chrome.FaintText, FontSize = 11.5, Margin = new Thickness(0, 7, 0, 0), Tag = "atelier-tool-note" });
            var card = new Border
            {
                Width = 268, MinHeight = 118, Margin = new Thickness(0, 6, 12, 6), Padding = new Thickness(14, 12, 14, 12), CornerRadius = new CornerRadius(8),
                Background = Chrome.CardBg, BorderBrush = Chrome.Border, BorderThickness = new Thickness(1), Cursor = new Cursor(StandardCursorType.Hand), Child = column, Tag = "atelier-tool:" + screen.Key
            };
            card.PointerEntered += delegate { card.BorderBrush = Chrome.Accent; };
            card.PointerExited += delegate { card.BorderBrush = Chrome.Border; };
            var key = screen.Key;
            card.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) { if (e.InitialPressMouseButton == MouseButton.Left) Choose(key); };
            Reachable(card, screen.Title, delegate { Choose(key); });
            return card;
        }

        // ================================================================ briques communes

        private static TextBlock Heading(string text)
        {
            return new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, Margin = new Thickness(0, 22, 0, 4) };
        }

        private static TextBlock Paragraph(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, TextWrapping = TextWrapping.Wrap, MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
        }

        // — Sonde.
        internal void ShowForProbe(string tool) { Show(tool); }
        internal string ToolForProbe { get { return _tool; } }
        /// <summary>Ouvre un outil ou une boîte par sa clé (la palette Ctrl+, — 24/12).</summary>
        internal void OpenTool(string tool) { if (ScreenByKey(tool) != null) Show(tool); }
        internal static Screen ScreenByKey(string key) { return ScreenOf(key); }
        internal void CloseFilesForProbe() { DropWork(); }
        /// <summary>Rend tous les fichiers tenus (avant de retirer un moteur depuis les Préférences).</summary>
        internal void ReleaseFiles() { DropWork(); var screen = ScreenOf(_tool); if (screen != null && screen.Box != null) Show(_tool); }
    }
}
