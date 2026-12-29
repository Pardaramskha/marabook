using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace Marabook.App
{
    /// <summary>LE seul endroit où l'on fabrique un bouton (porté de
    /// View/Buttons.cs) : trois formes — icône seule (carré), texte, icône +
    /// texte — à deux hauteurs (32 px dans les barres principales, 26 px dans
    /// les barres compactes), rayon 6 px, trois apparences : calme, contour,
    /// principal. L'icône suit la couleur du texte (liée au Foreground du
    /// bouton), donc l'état.</summary>
    public static class Buttons
    {
        public const double Bar = 32;
        public const double Compact = 26;
        public const double IconSize = 16;

        public enum Look { Calm, Outline, Primary }

        public static Button Icon(string icon, string tooltip, double height, Look look)
        {
            var button = new Button { Padding = new Thickness(0), Width = height };
            button.Content = IconContent(button, icon);
            Dress(button, tooltip, height, look);
            return button;
        }

        /// <summary>LE « Fermer » des panneaux du rail (27/10, Rémi : « unifier
        /// les boutons Fermer ») : la croix du jeu, calme, compacte — partout la même.</summary>
        public static Button Close(string tooltip)
        {
            var button = Icon("x-bold", tooltip, Compact, Look.Calm); // la croix X (27/10, Rémi), pas « exclude »
            button.Tag = "rail-close"; // sonde
            return button;
        }

        public static Button Text(string label, string tooltip, double height, Look look)
        {
            var button = new Button { Content = TextContent(label), Padding = new Thickness(10, 0, 10, 0) };
            Dress(button, tooltip, height, look);
            return button;
        }

        public static Button IconText(string icon, string label, string tooltip, double height, Look look)
        {
            var button = new Button { Padding = new Thickness(8, 0, 10, 0) };
            button.Content = IconTextContent(button, icon, label);
            Dress(button, tooltip, height, look);
            return button;
        }

        // ---- le bouton de retour

        public const string BackTag = "back";
        /// <summary>La largeur au-delà de laquelle le nom de l'endroit s'abrège avec « … ».</summary>
        public const double BackNameMax = 170;

        /// <summary>LE BOUTON « RETOUR » (26/12/2026, Rémi : un seul bouton de retour). Six vues en avaient
        /// six différents — « ← Retour », une flèche nue, une flèche discrète, « ← Atelier ». Le modèle est
        /// celui de l'Atelier : LA FLÈCHE ET LE NOM DE L'ENDROIT OÙ L'ON REVIENT (« ← Chronologie »,
        /// « ← Personnages »). Même hauteur, mêmes marges, à gauche du bandeau ; un nom trop long s'abrège,
        /// l'infobulle le donne en entier.</summary>
        public static Button Back(string place, string tooltip = null)
        {
            var button = new Button { Padding = new Thickness(8, 0, 10, 0), Margin = new Thickness(0, 0, 12, 0), Tag = BackTag };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var glyph = IconContent(button, "arrow-left-bold");
            glyph.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(glyph);
            row.Children.Add(new TextBlock { VerticalAlignment = VerticalAlignment.Center, MaxWidth = BackNameMax, TextTrimming = TextTrimming.CharacterEllipsis });
            button.Content = row;
            Dress(button, null, Bar, Look.Outline);
            button.VerticalAlignment = VerticalAlignment.Center;
            SetBack(button, place, tooltip);
            return button;
        }

        /// <summary>L'endroit où le bouton de retour ramène a changé : son libellé, son infobulle et son nom suivent.</summary>
        public static void SetBack(Button button, string place, string tooltip = null)
        {
            if (button == null) return;
            if (string.IsNullOrWhiteSpace(place)) place = "Retour";
            var row = button.Content as StackPanel;
            var label = row == null || row.Children.Count < 2 ? null : row.Children[1] as TextBlock;
            if (label != null) label.Text = place;
            ToolTip.SetTip(button, tooltip ?? "Revenir à « " + place + " »");
            Avalonia.Automation.AutomationProperties.SetName(button, "Retour : " + place);
        }

        /// <summary>Le nom porté par un bouton de retour (sondes).</summary>
        public static string BackPlace(Button button)
        {
            var row = button == null ? null : button.Content as StackPanel;
            var label = row == null || row.Children.Count < 2 ? null : row.Children[1] as TextBlock;
            return label == null ? null : label.Text;
        }

        /// <summary>Une entrée du bouton « Nouveau ▾ ».</summary>
        public sealed class MenuEntry
        {
            public string Icon, Label, Tip;
            public Action Run;
            /// <summary>Faux : l'entrée est absente du menu (un profil la cache).</summary>
            public Func<bool> Shown;
            public MenuEntry(string icon, string label, Action run, string tip = null, Func<bool> shown = null) { Icon = icon; Label = label; Run = run; Tip = tip; Shown = shown; }
        }

        /// <summary>LE BOUTON « NOUVEAU ▾ » (26/11/2026, Rémi : la barre de commande des vues) — UN bouton principal
        /// qui déroule ce que la vue sait créer, à la place d'une rangée de « Nouveau… » qui passait sur deux lignes
        /// (cinq sur un livre, cinq sur les Fiches). Les autres actions de la barre deviennent des boutons discrets.</summary>
        public static Button NewMenu(string tooltip, double height, params MenuEntry[] entries)
        {
            var button = IconText("plus-bold", "Nouveau ▾", tooltip, height, Look.Primary);
            button.Tag = "new-menu";
            button.Click += delegate
            {
                var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
                foreach (var entry in entries)
                {
                    if (entry == null || (entry.Shown != null && !entry.Shown())) continue;
                    var run = entry.Run;
                    var item = new MenuItem { Header = entry.Label, Tag = "new:" + entry.Label };
                    if (entry.Icon != null) item.Icon = Icons.Make(entry.Icon, 14, Chrome.Ink);
                    if (entry.Tip != null) ToolTip.SetTip(item, entry.Tip);
                    // Après la fermeture du menu : une entrée peut en ouvrir un autre, sur le même bouton.
                    item.Click += delegate { Avalonia.Threading.Dispatcher.UIThread.Post(delegate { if (run != null) run(); }, Avalonia.Threading.DispatcherPriority.Background); };
                    menu.Items.Add(item);
                }
                Ui.ShowMenu(menu, button);
            };
            return button;
        }

        /// <summary>Sonde : les libellés que « Nouveau ▾ » déroulerait.</summary>
        internal static System.Collections.Generic.List<string> NewMenuLabelsForProbe(MenuEntry[] entries)
        {
            var labels = new System.Collections.Generic.List<string>();
            foreach (var entry in entries) if (entry != null && (entry.Shown == null || entry.Shown())) labels.Add(entry.Label);
            return labels;
        }

        /// <summary>Le GRAND CARRÉ du ruban : icône en haut au centre, libellé
        /// dessous, toute la hauteur du ruban.</summary>
        public static Button Big(string icon, string label, string tooltip, double size, Look look)
        {
            var button = new Button();
            button.Content = BigContent(button, icon, label);
            DressBig(button, tooltip, size, look);
            return button;
        }

        public static ToggleButton BigToggle(string icon, string label, string tooltip, double size, Look look)
        {
            var button = new ToggleButton();
            button.Content = BigContent(button, icon, label);
            DressBig(button, tooltip, size, look);
            return button;
        }

        public static ToggleButton IconToggle(string icon, string tooltip, double height)
        {
            return IconToggle(icon, tooltip, height, Look.Calm);
        }

        public static ToggleButton IconToggle(string icon, string tooltip, double height, Look look)
        {
            var button = new ToggleButton { Padding = new Thickness(0), Width = height };
            button.Content = IconContent(button, icon);
            Dress(button, tooltip, height, look);
            return button;
        }

        public static ToggleButton TextToggle(string label, string tooltip, double height)
        {
            return TextToggle(label, tooltip, height, Look.Calm);
        }

        public static ToggleButton TextToggle(string label, string tooltip, double height, Look look)
        {
            var button = new ToggleButton { Content = TextContent(label), Padding = new Thickness(10, 0, 10, 0) };
            Dress(button, tooltip, height, look);
            return button;
        }

        public static ToggleButton IconTextToggle(string icon, string label, string tooltip, double height)
        {
            return IconTextToggle(icon, label, tooltip, height, Look.Calm);
        }

        public static ToggleButton IconTextToggle(string icon, string label, string tooltip, double height, Look look)
        {
            var button = new ToggleButton { Padding = new Thickness(8, 0, 10, 0) };
            button.Content = IconTextContent(button, icon, label);
            Dress(button, tooltip, height, look);
            return button;
        }

        // ---- le nom pour les lecteurs d'écran

        /// <summary>Le nom que NOUS avons posé (pour le remplacer quand le libellé change, sans jamais
        /// écraser un nom donné à la main par un dialogue).</summary>
        private static readonly AttachedProperty<string> AutoNameProperty = AvaloniaProperty.RegisterAttached<Button, string>("AutoName", typeof(Buttons));
        private static bool _namesInstalled;

        /// <summary>UN NOM POUR CHAQUE BOUTON (24/12, revue 2.0.0) : un bouton dont le contenu n'est pas une
        /// simple chaîne — une icône, une icône et son libellé — s'annonçait par le nom de sa classe
        /// (« Avalonia.Controls.TextBlock », « Marabook.App.Icons+Icon »). Chaque bouton porte maintenant
        /// son libellé, sinon son infobulle sans le raccourci clavier. Les fabriques le posent à la
        /// naissance ; les boutons faits ailleurs le reçoivent en entrant dans une fenêtre, et le nom
        /// suit un libellé, un contenu ou une infobulle qui change ensuite.</summary>
        public static void InstallNames()
        {
            if (_namesInstalled) return;
            _namesInstalled = true;
            Control.LoadedEvent.AddClassHandler<Button>(delegate(Button button, RoutedEventArgs e) { Rename(button); });
            ContentControl.ContentProperty.Changed.AddClassHandler<Button>(delegate(Button button, AvaloniaPropertyChangedEventArgs e) { Rename(button); });
            ToolTip.TipProperty.Changed.AddClassHandler<Button>(delegate(Button button, AvaloniaPropertyChangedEventArgs e) { Rename(button); });
            TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>(delegate(TextBlock text, AvaloniaPropertyChangedEventArgs e)
            {
                if (text.Parent == null) return; // en construction : la fabrique ou l'entrée en fenêtre s'en charge
                ILogical up = text;
                while (up != null && !(up is Button)) up = up.LogicalParent; // (une bascule est un bouton)
                if (up != null) Rename((Button)up);
            });
        }

        /// <summary>Pose (ou met à jour) le nom du bouton. Un nom donné par ailleurs n'est pas touché.</summary>
        internal static void Rename(Button button)
        {
            var current = AutomationProperties.GetName(button);
            var ours = button.GetValue(AutoNameProperty);
            if (!string.IsNullOrEmpty(current) && current != ours) return;
            var name = NameOf(button);
            if (name == (current ?? "")) return;
            button.SetValue(AutoNameProperty, name);
            AutomationProperties.SetName(button, name);
        }

        /// <summary>Le libellé s'il existe, sinon l'infobulle sans son raccourci ; vide si rien ne le dit.</summary>
        internal static string NameOf(Button button)
        {
            var label = Collapse(TextIn(button.Content));
            if (label.Length > 0) return label.EndsWith(" ▾", StringComparison.Ordinal) ? label.Substring(0, label.Length - 2) : label;
            return TipName(TextIn(ToolTip.GetTip(button)));
        }

        /// <summary>Le texte qu'un contenu montre : la chaîne, ou celui de ses blocs de texte, dans l'ordre.</summary>
        private static string TextIn(object content)
        {
            var text = content as string;
            if (text != null) return text;
            var block = content as TextBlock;
            if (block != null)
            {
                if (!string.IsNullOrEmpty(block.Text) || block.Inlines == null) return block.Text ?? "";
                // Un libellé fait de segments (une partie en gras, une autre non) : leurs textes, bout à bout.
                var runs = new System.Text.StringBuilder();
                foreach (var inline in block.Inlines)
                {
                    var run = inline as Avalonia.Controls.Documents.Run;
                    if (run != null) runs.Append(run.Text);
                }
                return runs.ToString();
            }
            var logical = content as ILogical;
            if (logical == null) return "";
            var parts = new System.Collections.Generic.List<string>();
            foreach (var child in logical.LogicalChildren)
            {
                var part = TextIn(child);
                if (part.Trim().Length > 0) parts.Add(part);
            }
            return string.Join(" ", parts.ToArray());
        }

        private static string Collapse(string text)
        {
            return string.Join(" ", (text ?? "").Split(new[] { ' ', '\n', '\r', '\t', '\u00A0', '\u202F' }, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>D'une infobulle, le nom : sa première phrase, sans le raccourci entre parenthèses qui la
        /// termine (« Fermer (Échap) » → « Fermer »). Une parenthèse qui contient une espace est de la
        /// prose, pas un raccourci : elle reste.</summary>
        internal static string TipName(string tip)
        {
            tip = (tip ?? "").Trim();
            var line = tip.IndexOf('\n');
            if (line >= 0) tip = tip.Substring(0, line).Trim();
            var sentence = tip.IndexOf(". ", StringComparison.Ordinal);
            if (sentence > 0) tip = tip.Substring(0, sentence);
            tip = Collapse(tip);
            if (tip.EndsWith(")", StringComparison.Ordinal))
            {
                var open = tip.LastIndexOf(" (", StringComparison.Ordinal);
                if (open > 0 && tip.IndexOf(' ', open + 2) < 0) tip = tip.Substring(0, open);
            }
            return tip.TrimEnd('.', ' ');
        }

        // ---- habillage

        private static void Dress(TemplatedControl button, string tooltip, double height, Look look)
        {
            button.Height = height;
            button.MinHeight = height;
            button.FontSize = 13;
            button.Focusable = false; // le clavier reste au texte
            if (!string.IsNullOrEmpty(tooltip)) ToolTip.SetTip(button, tooltip);
            Rename((Button)button); // le nom pour les lecteurs d'écran, dès la fabrique (24/12)
            ApplyLook(button, look);
        }

        private static void DressBig(TemplatedControl button, string tooltip, double size, Look look)
        {
            button.Height = size;
            button.MinWidth = size;
            // 18 + 2 + deux lignes naturelles (13,3 chacune) = 47, sous les 49
            // disponibles. La hauteur de ligne forcée à 12 px (13/09) rognait
            // les descendantes de la seconde ligne (« d'impression », 28/09).
            button.Padding = new Thickness(6, 3, 6, 2);
            button.VerticalAlignment = VerticalAlignment.Top;
            button.FontSize = 11;
            button.Focusable = false;
            if (!string.IsNullOrEmpty(tooltip)) ToolTip.SetTip(button, tooltip);
            Rename((Button)button); // le nom pour les lecteurs d'écran, dès la fabrique (24/12)
            ApplyLook(button, look);
        }

        private static void ApplyLook(TemplatedControl button, Look look)
        {
            if (!button.Classes.Contains(Theme.Owned)) button.Classes.Add(Theme.Owned);
            button.Classes.Remove(Theme.Calm);
            button.Classes.Remove(Theme.Primary);
            if (look == Look.Calm) button.Classes.Add(Theme.Calm);
            else if (look == Look.Primary) button.Classes.Add(Theme.Primary);
        }

        // ---- contenus

        /// <summary>L'icône dans la couleur du texte du bouton (liaison au
        /// Foreground : elle suit l'état actif, principal, désactivé).</summary>
        private static Control IconContent(TemplatedControl owner, string icon)
        {
            var glyph = Icons.Make(icon, IconSize, owner.Foreground);
            var path = glyph as Path;
            if (path != null) path.Bind(Shape.FillProperty, owner.GetObservable(TemplatedControl.ForegroundProperty));
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            return glyph;
        }

        internal static Control TextContent(string label)
        {
            return new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        }

        private static Control IconTextContent(TemplatedControl owner, string icon, string label)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var glyph = IconContent(owner, icon);
            glyph.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(glyph);
            row.Children.Add(TextContent(label));
            return row;
        }

        private static Control BigContent(TemplatedControl owner, string icon, string label)
        {
            var column = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
            var glyph = Icons.Make(icon, 18, owner.Foreground);
            var path = glyph as Path;
            if (path != null) path.Bind(Shape.FillProperty, owner.GetObservable(TemplatedControl.ForegroundProperty));
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.Margin = new Thickness(0, 0, 0, 2);
            column.Children.Add(glyph);
            var text = new TextBlock
            {
                Text = label,
                FontSize = 11,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 88
            };
            // Avalonia remesure un TextBlock replié à la largeur EXACTE qu'il
            // a annoncée : le dernier mot d'une ligne pouvait alors ne plus y
            // tenir (arrondi) et se faire rogner au bord du bouton
            // (« d'impression » coupé, 27/09). La largeur mesurée est un
            // plancher, avec deux pixels d'air.
            text.Measure(new Size(88, double.PositiveInfinity));
            if (text.DesiredSize.Width > 0) text.MinWidth = Math.Ceiling(text.DesiredSize.Width) + 2;
            column.Children.Add(text);
            return column;
        }
    }
}
