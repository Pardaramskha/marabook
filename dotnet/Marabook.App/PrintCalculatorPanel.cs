using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LE CALCULATEUR D'IMPRESSION (2.1.0, 29/12/2026, Rémi) — dans
    /// l'onglet « Gabarits &amp; Format » d'un livre, cerclé du bleu des outils
    /// (comme les calculateurs de la section Univers) : ce n'est pas un réglage
    /// du livre, rien n'y est enregistré. Nombre de pages (celui du livre, ou
    /// un autre), papier, reliure, couverture → l'épaisseur approximative de la
    /// TRANCHE, la couverture à plat et le poids d'un exemplaire. Le calcul
    /// est dans Model/PrintEstimate.cs.</summary>
    public class PrintCalculatorPanel : Decorator
    {
        private BinderItem _book;
        private Func<BinderItem, int> _pageCounter;
        private readonly TextBox _pages, _grams, _bulk;
        private readonly ComboBox _paper, _binding, _cover;
        private readonly TextBlock _spine, _details, _bindingNote;
        private readonly StackPanel _warnings;
        private readonly Button _fromBook;
        private bool _syncing;
        private string _pagesWritten; // ce que le calculateur a écrit lui-même dans le champ des pages
        private bool _manualPages; // un nombre tapé : le livre ne le remplace plus tant qu'on ne le redemande pas
        private int _bookPages = -1;

        // Les choix tiennent d'un livre à l'autre, le temps de la session.
        private static int _paperChoice, _bindingChoice, _coverChoice = 1;
        private static readonly double[] CoverGrams = { 250, 300, 350 };

        internal TextBox PagesForProbe { get { return _pages; } }
        internal TextBox GramsForProbe { get { return _grams; } }
        internal TextBox BulkForProbe { get { return _bulk; } }
        internal ComboBox PaperForProbe { get { return _paper; } }
        internal ComboBox BindingForProbe { get { return _binding; } }
        internal string SpineForProbe { get { return _spine.Text; } }
        internal string DetailsForProbe { get { return _details.Text; } }
        internal int WarningsForProbe { get { return _warnings.Children.Count; } }
        internal PrintEstimate.Result ResultForProbe { get; private set; }

        public PrintCalculatorPanel()
        {
            var body = new StackPanel();
            var inputs = new WrapPanel();

            _pages = Field(64, "print-pages", "Le nombre de pages du bloc intérieur, pages blanches comprises");
            // TextChanged part au tour de boucle SUIVANT : un drapeau levé le temps d'écrire le champ est déjà
            // retombé — on reconnaît ce que le calculateur a écrit lui-même à sa valeur (_pagesWritten).
            _pages.TextChanged += delegate { if (_syncing) return; if (_pages.Text != _pagesWritten) _manualPages = true; Compute(); };
            _fromBook = Buttons.Icon("arrow-counter-clockwise", "Reprendre le nombre de pages du livre, tel qu'il est composé", Buttons.Compact, Buttons.Look.Outline);
            _fromBook.Tag = "print-pages-from-book";
            _fromBook.Margin = new Thickness(4, 0, 0, 0);
            _fromBook.VerticalAlignment = VerticalAlignment.Bottom;
            _fromBook.Click += delegate { _manualPages = false; RefreshPages(); };
            var pagesRow = new StackPanel { Orientation = Orientation.Horizontal };
            pagesRow.Children.Add(_pages);
            pagesRow.Children.Add(_fromBook);
            inputs.Children.Add(Column("Pages", pagesRow));

            _paper = new ComboBox { Width = 220, Tag = "print-paper", [ToolTip.TipProperty] = "Le papier de l'intérieur : son grammage et sa main donnent l'épaisseur d'une feuille" };
            foreach (var paper in PrintEstimate.Papers) _paper.Items.Add(paper.Name);
            inputs.Children.Add(Column("Papier intérieur", _paper));

            _grams = Field(56, "print-grams", "Le grammage du papier, en grammes par mètre carré");
            inputs.Children.Add(Column("Grammage (g/m²)", _grams));
            _bulk = Field(56, "print-bulk", "La main du papier : son volume, en cm³ par gramme. À grammage égal, un bouffant (1,5 à 2) est plus épais qu'un offset (1,2 à 1,3) ou qu'un couché (0,8 à 0,9). Votre imprimeur la donne pour chacun de ses papiers.");
            inputs.Children.Add(Column("Main", _bulk));

            _binding = new ComboBox { Width = 210, Tag = "print-binding", [ToolTip.TipProperty] = "La reliure : ce qu'elle ajoute au dos, et les nombres de pages qu'elle accepte" };
            foreach (var binding in PrintEstimate.Bindings) _binding.Items.Add(binding.Name);
            inputs.Children.Add(Column("Reliure", _binding));

            _cover = new ComboBox { Width = 90, Tag = "print-cover", [ToolTip.TipProperty] = "Le grammage de la carte de couverture (souple) : ses deux plats s'ajoutent à la tranche" };
            foreach (var grams in CoverGrams) _cover.Items.Add(grams.ToString("0") + " g");
            inputs.Children.Add(Column("Couverture", _cover));
            body.Children.Add(inputs);

            _spine = new TextBlock { Foreground = Chrome.Ink, FontSize = 20, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0), Tag = "print-spine" };
            body.Children.Add(_spine);
            _details = new TextBlock { Foreground = Chrome.Ink, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), Tag = "print-details" };
            body.Children.Add(_details);
            _warnings = new StackPanel { Margin = new Thickness(0, 4, 0, 0), Tag = "print-warnings" };
            body.Children.Add(_warnings);
            _bindingNote = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            body.Children.Add(_bindingNote);
            body.Children.Add(new TextBlock
            {
                Text = "Une estimation : (grammage ÷ 1000) × main × (pages ÷ 2), plus la couverture. Les mains proposées sont des valeurs usuelles — "
                    + "chaque imprimeur a ses papiers ; la cote qui fait foi est celle de son gabarit de couverture.",
                Foreground = Chrome.SoftText, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });

            _syncing = true;
            _paper.SelectedIndex = Math.Max(0, Math.Min(PrintEstimate.Papers.Length - 1, _paperChoice));
            _binding.SelectedIndex = Math.Max(0, Math.Min(PrintEstimate.Bindings.Length - 1, _bindingChoice));
            _cover.SelectedIndex = Math.Max(0, Math.Min(CoverGrams.Length - 1, _coverChoice));
            _pages.Text = _pagesWritten = "200";
            FillPaper();
            _syncing = false;

            _paper.SelectionChanged += delegate
            {
                if (_syncing || _paper.SelectedIndex < 0) return;
                _paperChoice = _paper.SelectedIndex;
                _syncing = true;
                FillPaper();
                _syncing = false;
                Compute();
            };
            _binding.SelectionChanged += delegate { if (_syncing || _binding.SelectedIndex < 0) return; _bindingChoice = _binding.SelectedIndex; Compute(); };
            _cover.SelectionChanged += delegate { if (_syncing || _cover.SelectedIndex < 0) return; _coverChoice = _cover.SelectedIndex; Compute(); };
            // Un grammage ou une main tapés : le papier devient « Personnalisé… ».
            EventHandler<TextChangedEventArgs> typed = delegate
            {
                if (_syncing) return;
                var custom = PrintEstimate.Papers.Length - 1;
                // Les valeurs du papier choisi, que le calculateur vient d'écrire : ce n'est pas une frappe.
                var chosen = PrintEstimate.Papers[Math.Max(0, _paper.SelectedIndex)];
                double g, m;
                var own = Number(_grams.Text, out g) && Number(_bulk.Text, out m) && Math.Abs(g - chosen.Grams) < 1e-9 && Math.Abs(m - chosen.Bulk) < 1e-9;
                if (_paper.SelectedIndex != custom && !own)
                {
                    _syncing = true;
                    _paper.SelectedIndex = custom;
                    _paperChoice = custom;
                    _syncing = false;
                }
                Compute();
            };
            _grams.TextChanged += typed;
            _bulk.TextChanged += typed;

            Child = AstrolabeUi.Section("Calculateur d'impression",
                "L'épaisseur approximative de la tranche, la couverture à plat et le poids d'un exemplaire, selon le papier et la reliure. Rien n'est enregistré dans le livre.",
                body, "print-calculator", "calculator-fill", true);
            Compute();
        }

        private static TextBox Field(double width, string tag, string tip)
        {
            return new TextBox { Width = width, Tag = tag, HorizontalAlignment = HorizontalAlignment.Left, [ToolTip.TipProperty] = tip };
        }

        private static Control Column(string label, Control field)
        {
            var column = new StackPanel { Margin = new Thickness(0, 0, 14, 6) };
            column.Children.Add(new TextBlock { Text = label, Foreground = Chrome.SoftText, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 3) });
            column.Children.Add(field);
            return column;
        }

        /// <summary>Le grammage et la main du papier choisi, dans leurs champs
        /// (« Personnalisé… » garde ce qui y est écrit).</summary>
        private void FillPaper()
        {
            var paper = PrintEstimate.Papers[Math.Max(0, _paper.SelectedIndex)];
            if (paper.Custom && !string.IsNullOrEmpty(_grams.Text)) return;
            _grams.Text = paper.Grams.ToString("0.#", CultureInfo.CurrentCulture);
            _bulk.Text = paper.Bulk.ToString("0.##", CultureInfo.CurrentCulture);
        }

        public void Load(BinderItem book, Func<BinderItem, int> pageCounter)
        {
            if (!ReferenceEquals(_book, book)) { _manualPages = false; _bookPages = -1; }
            _book = book;
            _pageCounter = pageCounter;
            Compute(); // le format du livre a pu changer
        }

        public void Clear() { _book = null; }

        /// <summary>Le nombre de pages du livre composé, repris dans le champ — à
        /// l'affichage de l'onglet (compter les pages compose chaque écrit),
        /// sauf si un nombre a été tapé.</summary>
        public void RefreshPages()
        {
            if (_book == null) return;
            if (_pageCounter != null) _bookPages = BookFlow.Analyse(_book, _pageCounter).Total;
            if (!_manualPages && _bookPages > 0)
            {
                _syncing = true;
                _pages.Text = _pagesWritten = _bookPages.ToString(CultureInfo.InvariantCulture);
                _syncing = false;
            }
            Compute();
        }

        private static bool Number(string text, out double value)
        {
            return double.TryParse((text ?? "").Trim().Replace(',', '.').Replace(" ", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private void Compute()
        {
            if (_spine == null) return;
            _warnings.Children.Clear();
            double pages, grams, bulk;
            var binding = PrintEstimate.Bindings[Math.Max(0, _binding.SelectedIndex)];
            _bindingNote.Text = binding.Note;
            _cover.IsEnabled = !binding.HardCover;
            if (!Number(_pages.Text, out pages) || pages < 1 || pages > 5000
                || !Number(_grams.Text, out grams) || grams < 30 || grams > 400
                || !Number(_bulk.Text, out bulk) || bulk < 0.5 || bulk > 3)
            {
                ResultForProbe = null;
                _spine.Text = "Tranche : —";
                _details.Text = "Indiquez un nombre de pages (1 à 5 000), un grammage (30 à 400 g/m²) et une main (0,5 à 3).";
                return;
            }
            var setup = _book != null && _book.Book != null ? _book.Book.Template : new PageSetup { PageWidthMm = 148, PageHeightMm = 210 };
            var bleed = _book != null && _book.Book != null ? _book.Book.BleedMm : 3;
            var result = PrintEstimate.Compute((int)Math.Round(pages), grams, bulk, binding, CoverGrams[Math.Max(0, _cover.SelectedIndex)],
                setup.PageWidthMm, setup.PageHeightMm, bleed);
            ResultForProbe = result;
            var culture = CultureInfo.CurrentCulture;

            _spine.Text = (binding.HasSpine ? "Tranche ≈ " : "Épaisseur ≈ ") + result.SpineMm.ToString("0.0", culture) + " mm";
            var lines = new List<string>();
            lines.Add("Bloc de " + result.Pages.ToString("N0", culture) + " pages : " + result.Sheets.ToString("N0", culture) + " feuilles de "
                + result.SheetMm.ToString("0.000", culture) + " mm, soit " + result.BlockMm.ToString("0.0", culture) + " mm ; le reste est la couverture"
                + (binding.ExtraMm > 0 ? " et la couture" : "") + ".");
            lines.Add((binding.HasSpine ? "Couverture à plat : " : "Couverture (les deux plats) : ")
                + result.CoverWidthMm.ToString("0.#", culture) + " × " + result.CoverHeightMm.ToString("0.#", culture) + " mm"
                + (binding.HasSpine ? " — quatrième, tranche, première" : "")
                + (bleed > 0 ? ", fond perdu de " + bleed.ToString("0.#", culture) + " mm compris" : ", sans fond perdu")
                + " (pages de " + (setup.PageWidthMm / 10).ToString("0.##", culture) + " × " + (setup.PageHeightMm / 10).ToString("0.##", culture) + " cm).");
            lines.Add("Poids d'un exemplaire : environ " + (Math.Round(result.WeightG / 5) * 5).ToString("N0", culture) + " g.");
            if (_bookPages > 0 && _manualPages && (int)Math.Round(pages) != _bookPages)
                lines.Add("Le livre composé fait " + _bookPages.ToString("N0", culture) + " pages.");
            foreach (var note in result.Notes) lines.Add(note);
            _details.Text = string.Join("\n", lines.ToArray());

            foreach (var warning in result.Warnings)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
                var icon = Alerts.Make(13, AlertLevel.Check);
                icon.VerticalAlignment = VerticalAlignment.Top;
                icon.Margin = new Thickness(0, 2, 7, 0);
                DockPanel.SetDock(icon, Dock.Left);
                row.Children.Add(icon);
                row.Children.Add(new TextBlock { Text = warning, Foreground = Chrome.Ink, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                _warnings.Children.Add(row);
            }
        }
    }
}
