using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>L'ONGLET « CARNET » de la page Correction (2.2.0, lot 7) : la mémoire d'une correction — les
    /// relevés des relecteurs et les alertes du correcteur que l'auteur a traitées, avec ce qu'ils sont
    /// devenus. La page n'a aucune règle : elle montre ProofNotebook (cœur). Les remarques des relecteurs
    /// restent des annotations dans le texte et des retours dans les Relectures ; le carnet n'en garde que
    /// l'identifiant et l'état.</summary>
    public partial class CorrectionPage
    {
        public const string TabNotebook = "carnet";
        private const int NotebookPage = 200;

        private string _nbState, _nbOrigin, _nbAuthor; // null : tout
        private string _nbSort = "";                    // "", "item", "origin", "state"
        private int _nbShown = NotebookPage;
        private NotebookImport _nbImport;
        private string _nbImportName = "";
        private bool _nbAuthorsOpen;
        // L'âge des alertes (nouvelle, manquée) au regard de l'analyse d'avant ; refait dès qu'un écrit est relu.
        private readonly Dictionary<string, AlertAge> _ages = new Dictionary<string, AlertAge>(StringComparer.Ordinal);

        internal NotebookImport ImportForProbe { get { return _nbImport; } }
        internal void ImportTextForProbe(string text) { ReadImport(text, "sonde.csv"); }
        internal void ApplyImportForProbe() { ApplyImport(); }
        internal string ExportForProbe(bool shownOnly) { return ProofNotebook.ToCsv(shownOnly ? NotebookRows() : _project.Notebook); }
        internal void NotebookFilterForProbe(string state, string origin, string author) { _nbState = state; _nbOrigin = origin; _nbAuthor = author; _nbShown = NotebookPage; Rebuild(); }
        internal void NotebookSortForProbe(string sort) { _nbSort = sort; Rebuild(); }
        internal List<NotebookEntry> NotebookRowsForProbe() { return NotebookRows(); }
        internal bool OpenEntryForProbe(NotebookEntry entry) { return OpenEntry(entry); }
        internal void RefreshNotebookForProbe() { RefreshNotebook(); Rebuild(); }
        internal AlertAge? AgeForProbe(BookAlert alert) { AlertAge age; return _ages.TryGetValue(AgeKey(alert), out age) ? age : (AlertAge?)null; }

        private void ResetNotebook()
        {
            _nbState = _nbOrigin = _nbAuthor = null;
            _nbSort = "";
            _nbShown = NotebookPage;
            _nbImport = null;
            _nbAuthorsOpen = false;
            _ages.Clear();
        }

        /// <summary>Les écrits du livre, à plat : ceux de la dernière analyse quand ils sont à jour.</summary>
        private Dictionary<string, IList<string>> FlatTexts()
        {
            var texts = new Dictionary<string, IList<string>>(StringComparer.Ordinal);
            if (Texts == null) return texts;
            foreach (var item in Texts())
            {
                var stamp = BookProof.StampOf(item.Document, null, null);
                KeyValuePair<string, string[]> kept;
                if (!_flats.TryGetValue(item.Id, out kept) || kept.Key != stamp)
                {
                    var flats = new string[item.Document.Paragraphs.Count];
                    for (var p = 0; p < flats.Length; p++) flats[p] = PivotEdit.FlatText(item.Document.Paragraphs[p]);
                    kept = new KeyValuePair<string, string[]>(stamp, flats);
                    _flats[item.Id] = kept;
                }
                texts[item.Id] = kept.Value;
            }
            return texts;
        }

        /// <summary>Met le carnet à jour d'après le texte courant : les relevés des relecteurs y entrent,
        /// chaque ligne suit son passage et prend son état.</summary>
        private void RefreshNotebook()
        {
            if (_project == null) return;
            if (Flush != null) Flush();
            var added = ProofNotebook.SyncReviews(_project);
            var project = _project;
            var changed = ProofNotebook.Refresh(_project.Notebook, FlatTexts(),
                delegate(string id) { var item = project.FindById(id); return item != null ? item.Title : null; },
                delegate(string id) { var item = project.FindById(id); return item != null ? project.AuthorOf(item) : null; });
            if ((added > 0 || changed > 0) && Restored != null) Restored(true, false);
        }

        private static string AgeKey(BookAlert alert)
        {
            return alert.ItemId + "|" + alert.Finding.RuleId + "|" + alert.Finding.ParagraphIndex + "|" + alert.Finding.Start + "|" + alert.Finding.Length + "|" + alert.Text;
        }

        /// <summary>À la fin d'une analyse complète : chaque alerte est nouvelle, déjà signalée ou manquée au
        /// regard de l'analyse d'avant ; puis le projet retient ce que celle-ci a vu.</summary>
        private void AfterAnalysis(List<BookAlert> alerts, bool reread)
        {
            if (_project == null || alerts == null) return;
            // Rien n'a été relu : les marques de l'analyse d'avant restent vraies.
            if (!reread) { RefreshNotebook(); return; }
            _ages.Clear();
            var texts = FlatTexts();
            var fresh = new Dictionary<string, ProofSeen>(StringComparer.Ordinal);
            foreach (var pair in texts)
            {
                var seen = new ProofSeen();
                foreach (var paragraph in pair.Value) seen.Paragraphs.Add(ProofSpot.AnchorOf(paragraph));
                fresh[pair.Key] = seen;
            }
            foreach (var alert in alerts)
            {
                IList<string> paragraphs;
                if (!texts.TryGetValue(alert.ItemId, out paragraphs) || alert.Finding.ParagraphIndex < 0 || alert.Finding.ParagraphIndex >= paragraphs.Count) continue;
                var text = paragraphs[alert.Finding.ParagraphIndex];
                var finding = alert.Finding;
                fresh[alert.ItemId].Alerts.Add(ProofNotebook.AlertKey(text, finding.RuleId, finding.Start, finding.Length));
                ProofSeen before;
                var key = AgeKey(alert);
                if (!_project.ProofSeen.TryGetValue(alert.ItemId, out before)) continue;
                var age = ProofNotebook.AgeOf(before, text, finding.RuleId, finding.Start, finding.Length);
                if (age != AlertAge.Known) _ages[key] = age;
            }
            // Un écrit sorti du livre lu garde ce qu'on y avait vu.
            foreach (var pair in fresh) _project.ProofSeen[pair.Key] = pair.Value;
            RefreshNotebook();
        }

        /// <summary>« nouvelle » ou « manquée », en petit, devant un passage des Relevés.</summary>
        private Run AgeRun(BookAlert alert)
        {
            AlertAge age;
            if (!_ages.TryGetValue(AgeKey(alert), out age)) return null;
            return new Run { Text = age == AlertAge.Missed ? "manquée · " : "nouvelle · ", Foreground = age == AlertAge.Missed ? Chrome.Warn : Chrome.Accent, FontSize = 12, FontWeight = FontWeight.SemiBold };
        }

        private string AgeSummary()
        {
            int fresh = 0, missed = 0;
            foreach (var alert in _findings)
            {
                AlertAge age;
                if (!_ages.TryGetValue(AgeKey(alert), out age)) continue;
                if (age == AlertAge.Missed) missed++; else fresh++;
            }
            if (fresh == 0 && missed == 0) return "";
            var parts = new List<string>();
            if (fresh > 0) parts.Add(Plural(fresh, "nouvelle", "nouvelles"));
            if (missed > 0) parts.Add(Plural(missed, "manquée", "manquées") + " (le passage n'avait pas changé)");
            return " Depuis la dernière analyse : " + string.Join(", ", parts.ToArray()) + ".";
        }

        // ------------------------------------------------------------ l'onglet

        private List<NotebookEntry> NotebookRows()
        {
            var rows = new List<NotebookEntry>();
            if (_project == null) return rows;
            foreach (var entry in _project.Notebook)
            {
                if (_nbState != null && entry.State != _nbState) continue;
                if (_nbOrigin != null && entry.OriginLabel != _nbOrigin) continue;
                if (_nbAuthor != null && entry.Author != _nbAuthor) continue;
                rows.Add(entry);
            }
            if (_nbSort.Length > 0)
            {
                var order = new Dictionary<NotebookEntry, int>();
                for (var i = 0; i < rows.Count; i++) order[rows[i]] = i;
                var sort = _nbSort;
                rows.Sort(delegate(NotebookEntry x, NotebookEntry y)
                {
                    var compared = sort == "item" ? string.Compare(x.ItemTitle, y.ItemTitle, StringComparison.CurrentCultureIgnoreCase)
                        : sort == "origin" ? string.Compare(x.OriginLabel, y.OriginLabel, StringComparison.CurrentCultureIgnoreCase)
                        : Array.IndexOf(NotebookEntry.States, x.State).CompareTo(Array.IndexOf(NotebookEntry.States, y.State));
                    return compared != 0 ? compared : order[x].CompareTo(order[y]); // un tri stable
                });
            }
            return rows;
        }

        private ComboBox FilterBox(string tag, string name, string all, List<string> values, List<string> labels, string current, Action<string> set)
        {
            var keys = new List<string> { null };
            var shown = new List<string> { all };
            for (var i = 0; i < values.Count; i++) { keys.Add(values[i]); shown.Add(labels[i]); }
            var box = new ComboBox { MinWidth = 150, Tag = tag, ItemsSource = shown, SelectedIndex = Math.Max(0, keys.IndexOf(current)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            Avalonia.Automation.AutomationProperties.SetName(box, name);
            ToolTip.SetTip(box, name);
            box.SelectionChanged += delegate
            {
                if (box.SelectedIndex < 0 || box.SelectedIndex >= keys.Count || keys[box.SelectedIndex] == current) return;
                set(keys[box.SelectedIndex]);
                _nbShown = NotebookPage;
                Rebuild();
            };
            return box;
        }

        private static Border StatePill(string state)
        {
            var ink = state == NotebookEntry.Done ? Chrome.Ok : state == NotebookEntry.Gone ? Chrome.Warn : state == NotebookEntry.Dismissed ? Chrome.SoftText : Chrome.Accent;
            return new Border
            {
                Background = Chrome.AccentTint, CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = NotebookEntry.StateLabel(state), Foreground = ink, FontSize = 12, FontWeight = FontWeight.SemiBold }
            };
        }

        private static Grid NotebookGrid()
        {
            return new Grid { ColumnDefinitions = new ColumnDefinitions("170,*,180,130,40") };
        }

        private void BuildNotebook()
        {
            _title.Text = "Carnet";
            _lead.Text = "Tout ce qui a été relevé, par Marabook ou par un relecteur, et ce que c'est devenu d'une version à l'autre.";
            if (_project == null) { _lead.Text = "Ouvrez un projet : le carnet est le sien."; return; }
            var import = Buttons.Text("Importer", "Lire un tableau de relevés (CSV) ; Marabook montre ce qu'il a compris avant d'écrire", Buttons.Bar, Buttons.Look.Outline);
            import.Tag = "notebook-import";
            import.Click += async delegate
            {
                var path = await Ui.PickOpenFile(this, "Importer des relevés", "Tableau (*.csv;*.tsv;*.txt)|*.csv;*.tsv;*.txt");
                if (path == null) return;
                string text;
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    try { text = new UTF8Encoding(false, true).GetString(bytes); }
                    catch (ArgumentException) { text = Encoding.GetEncoding(1252).GetString(bytes); } // un tableur d'avant l'UTF-8
                }
                catch (Exception error) { _status.Text = "Le tableau n'a pas pu être lu : " + error.Message; return; }
                ReadImport(text, Path.GetFileName(path));
            };
            _tools.Children.Add(import);
            var export = Buttons.Text("Exporter", "Écrire le carnet en tableau (CSV), ouvrable dans un tableur", Buttons.Bar, Buttons.Look.Outline);
            export.Tag = "notebook-export";
            export.Margin = new Thickness(6, 0, 0, 0);
            var menu = new MenuFlyout();
            var everything = new MenuItem { Header = "Tout le carnet…" };
            everything.Click += delegate { Export(_project.Notebook, "carnet"); };
            var shownOnly = new MenuItem { Header = _nbAuthor != null ? "Les lignes de " + _nbAuthor + "…" : "Les lignes montrées…" };
            shownOnly.Click += delegate { Export(NotebookRows(), _nbAuthor != null ? "carnet-" + _nbAuthor : "carnet-filtre"); };
            var template = new MenuItem { Header = "Un exemple à remplir…" };
            template.Click += delegate { Save(ProofNotebook.Template(), "carnet-exemple"); };
            menu.Items.Add(everything);
            menu.Items.Add(shownOnly);
            menu.Items.Add(new Separator());
            menu.Items.Add(template);
            export.Flyout = menu;
            _tools.Children.Add(export);

            // Les filtres : état, origine, auteur — celui-ci seulement quand le livre a plusieurs voix.
            var origins = new List<string>();
            var authors = new List<string>();
            foreach (var entry in _project.Notebook)
            {
                if (!origins.Contains(entry.OriginLabel)) origins.Add(entry.OriginLabel);
                if (entry.Author.Length > 0 && !authors.Contains(entry.Author)) authors.Add(entry.Author);
            }
            if (_nbOrigin != null && !origins.Contains(_nbOrigin)) _nbOrigin = null;
            if (_nbAuthor != null && !authors.Contains(_nbAuthor)) _nbAuthor = null;
            _levels.IsVisible = _project.Notebook.Count > 0;
            var states = new List<string>(NotebookEntry.States);
            _levels.Children.Add(FilterBox("notebook-state", "État des relevés montrés", "Tous les états", states, states.ConvertAll(NotebookEntry.StateLabel), _nbState, delegate(string v) { _nbState = v; }));
            _levels.Children.Add(FilterBox("notebook-origin", "Origine des relevés montrés", "Toutes les origines", origins, origins, _nbOrigin, delegate(string v) { _nbOrigin = v; }));
            if (authors.Count > 1 || _nbAuthor != null)
                _levels.Children.Add(FilterBox("notebook-author", "Auteur ou autrice des écrits montrés", "Tous les auteurs", authors, authors, _nbAuthor, delegate(string v) { _nbAuthor = v; }));
            var voices = Buttons.Text(_nbAuthorsOpen ? "Replier les auteurs" : "Auteurs des écrits…", "Dire qui a écrit chaque écrit, pour un recueil à plusieurs voix", Buttons.Compact, Buttons.Look.Outline);
            voices.Tag = "notebook-authors";
            voices.Click += delegate { _nbAuthorsOpen = !_nbAuthorsOpen; Rebuild(); };
            _levels.Children.Add(voices);

            if (_nbImport != null) _rows.Children.Add(ImportPanel());
            if (_nbAuthorsOpen) _rows.Children.Add(AuthorsPanel());

            var rows = NotebookRows();
            if (_project.Notebook.Count == 0)
            {
                _rows.Children.Add(Empty("Le carnet est vide. Y entrent les remarques des relecteurs, les alertes que vous corrigez ou écartez dans le texte, et les tableaux importés."));
                return;
            }
            var header = NotebookGrid();
            header.Margin = new Thickness(18, 10, 18, 8);
            AddCell(header, 0, SortHeader("Écrit", "item"));
            AddCell(header, 1, new TextBlock { Text = "Relevé", Foreground = Chrome.SoftText, FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            AddCell(header, 2, SortHeader("Origine", "origin"));
            AddCell(header, 3, SortHeader("État", "state"));
            _rows.Children.Add(header);
            if (rows.Count == 0) _rows.Children.Add(Empty("Aucune ligne pour ces filtres."));
            var shown = 0;
            foreach (var entry in rows)
            {
                if (shown++ >= _nbShown) break;
                _rows.Children.Add(new Border { Height = 1, Background = Chrome.Border });
                _rows.Children.Add(NotebookRow(entry));
            }
            if (rows.Count > _nbShown)
            {
                var more = Buttons.Text("Montrer les " + Math.Min(NotebookPage, rows.Count - _nbShown) + " suivantes", "Le carnet se montre par pages de " + NotebookPage + " lignes", Buttons.Compact, Buttons.Look.Outline);
                more.Tag = "notebook-more";
                more.Margin = new Thickness(18, 8, 18, 10);
                more.HorizontalAlignment = HorizontalAlignment.Left;
                more.Click += delegate { _nbShown += NotebookPage; Rebuild(); };
                _rows.Children.Add(more);
            }
            int done = 0, todo = 0, dismissed = 0, gone = 0;
            foreach (var entry in rows)
            {
                if (entry.State == NotebookEntry.Done) done++;
                else if (entry.State == NotebookEntry.Dismissed) dismissed++;
                else if (entry.State == NotebookEntry.Gone) gone++;
                else todo++;
            }
            _foot.Text = Plural(rows.Count, "relevé", "relevés") + "   ·   " + Plural(done, "fait", "faits") + "   ·   " + todo + " à faire   ·   " + Plural(dismissed, "écarté", "écartés")
                + "   ·   " + Plural(gone, "passage disparu", "passages disparus");
        }

        private Control SortHeader(string label, string sort)
        {
            var on = _nbSort == sort;
            var button = new Button
            {
                Content = new TextBlock { Text = label + (on ? " ▾" : ""), Foreground = on ? Chrome.Ink : Chrome.SoftText, FontSize = 12, FontWeight = FontWeight.SemiBold },
                Tag = "notebook-sort-" + sort, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left
            };
            ToolTip.SetTip(button, on ? "Revenir à l'ordre d'entrée au carnet" : "Trier par « " + label + " »");
            button.Click += delegate { _nbSort = on ? "" : sort; Rebuild(); };
            return button;
        }

        private Control NotebookRow(NotebookEntry entry)
        {
            var grid = NotebookGrid();
            grid.Margin = new Thickness(18, 4, 18, 4);
            grid.Tag = "notebook-row";
            AddCell(grid, 0, new TextBlock { Text = entry.ItemTitle, Foreground = Chrome.Ink, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var block = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Chrome.Ink };
            if (entry.Proposal.Length > 0)
            {
                block.Inlines.Add(new Run { Text = entry.Passage, TextDecorations = TextDecorations.Strikethrough, Foreground = Chrome.SoftText });
                block.Inlines.Add(new Run { Text = " " });
                block.Inlines.Add(new Run { Text = entry.Proposal, FontWeight = FontWeight.Bold });
            }
            else block.Inlines.Add(new Run { Text = "« " + entry.Passage + " »" });
            if (entry.Note.Length > 0) block.Inlines.Add(new Run { Text = "  —  " + entry.Note.Replace('\n', ' '), Foreground = Chrome.SoftText });
            var passage = new Button
            {
                Content = block, Tag = "notebook-passage", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(6, 6, 6, 6), Margin = new Thickness(0, 0, 10, 0)
            };
            Avalonia.Automation.AutomationProperties.SetName(passage, entry.ItemTitle + " : " + entry.Passage + (entry.Proposal.Length > 0 ? ", proposé : " + entry.Proposal : ""));
            ToolTip.SetTip(passage, entry.State == NotebookEntry.Gone ? "Ce passage n'est plus dans le texte" : "Ouvrir ce passage dans « " + entry.ItemTitle + " »");
            passage.Click += delegate { OpenEntry(entry); };
            AddCell(grid, 1, passage);
            AddCell(grid, 2, new TextBlock { Text = entry.OriginLabel, Foreground = Chrome.Ink, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            AddCell(grid, 3, StatePill(entry.State));
            var more = Buttons.Text("⋯", "Changer l'état de ce relevé, ou le retirer du carnet", Buttons.Compact, Buttons.Look.Outline);
            more.Tag = "notebook-more-actions";
            Avalonia.Automation.AutomationProperties.SetName(more, "Actions sur ce relevé");
            var menu = new MenuFlyout();
            Action<string, Action> add = delegate(string label, Action act)
            {
                var item = new MenuItem { Header = label };
                item.Click += delegate { act(); if (Restored != null) Restored(true, false); RefreshNotebook(); Rebuild(); };
                menu.Items.Add(item);
            };
            if (entry.State != NotebookEntry.Done) add("Marquer « fait »", delegate { entry.State = NotebookEntry.Done; entry.Manual = true; });
            if (entry.State == NotebookEntry.Done || entry.State == NotebookEntry.Dismissed) add("Remettre « à faire »", delegate { entry.State = NotebookEntry.Todo; entry.Manual = false; });
            if (entry.State != NotebookEntry.Dismissed) add("Écarter", delegate { entry.State = NotebookEntry.Dismissed; entry.Manual = false; });
            menu.Items.Add(new Separator());
            add("Retirer du carnet", delegate { _project.Notebook.Remove(entry); });
            more.Flyout = menu;
            AddCell(grid, 4, more);
            return grid;
        }

        /// <summary>Ouvre le passage d'un relevé dans son écrit — s'il y est encore, et sans doute.</summary>
        private bool OpenEntry(NotebookEntry entry)
        {
            if (Texts == null) return false;
            var texts = FlatTexts();
            IList<string> paragraphs;
            int p = 0, s = 0;
            var length = entry.Passage.Length;
            texts.TryGetValue(entry.ItemId, out paragraphs);
            var found = paragraphs != null && ProofNotebook.Find(entry, paragraphs, out p, out s);
            if (!found && paragraphs != null && entry.Proposal.Length > 0
                && ProofNotebook.Locate(paragraphs, entry.Proposal, entry.Before, entry.After, entry.Rank, entry.Twins, false, out p, out s))
            {
                found = true; // fait : on montre la correction, là où elle est
                length = entry.Proposal.Length;
            }
            if (!found)
            {
                _status.Text = "Ce passage n'est plus dans « " + entry.ItemTitle + " » : Marabook ne vise rien plutôt que de viser à côté.";
                return false;
            }
            var text = paragraphs[p];
            int at;
            var excerpt = BookProof.Sentence(text, s, length, out at);
            Open(new BookAlert
            {
                ItemId = entry.ItemId, ItemTitle = entry.ItemTitle, Text = text.Substring(s, length), Excerpt = excerpt, ExcerptStart = at,
                Finding = new Finding { ParagraphIndex = p, Start = s, Length = length }
            });
            return true;
        }

        // ------------------------------------------------------------ import, export

        private void ReadImport(string text, string name)
        {
            if (_project == null || Texts == null) return;
            _nbImport = ProofNotebook.ReadImport(_project, text, Texts());
            _nbImportName = name ?? "";
            _status.Text = "";
            Rebuild();
        }

        private void ApplyImport()
        {
            if (_nbImport == null || _nbImport.Error != null) return;
            var added = _nbImport.Added.Count;
            var updated = _nbImport.Updated.Count;
            ProofNotebook.Apply(_project, _nbImport);
            _nbImport = null;
            if (Restored != null) Restored(true, false);
            RefreshNotebook();
            _status.Text = Plural(added, "ligne ajoutée", "lignes ajoutées") + " au carnet, " + Plural(updated, "mise à jour", "mises à jour") + ".";
            Rebuild();
        }

        /// <summary>Ce que l'import a compris, AVANT d'écrire : les comptes, les lignes écartées et pourquoi.</summary>
        private Control ImportPanel()
        {
            var panel = new StackPanel { Margin = new Thickness(18, 12, 18, 12), Tag = "notebook-import-panel" };
            panel.Children.Add(new TextBlock { Text = "Import de « " + _nbImportName + " »", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold });
            panel.Children.Add(new TextBlock
            {
                Text = _nbImport.Error ?? "Séparateur lu : " + (_nbImport.Separator == ";" ? "point-virgule" : _nbImport.Separator == "," ? "virgule" : _nbImport.Separator) + ". " + _nbImport.Describe() + " Rien n'est encore écrit.",
                Foreground = _nbImport.Error != null ? Chrome.Warn : Chrome.Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4)
            });
            var shown = 0;
            foreach (var entry in _nbImport.Added)
            {
                if (shown++ >= 5) break;
                panel.Children.Add(new TextBlock
                {
                    Text = "+ " + entry.ItemTitle + " : « " + entry.Passage + " »" + (entry.Proposal.Length > 0 ? " → « " + entry.Proposal + " »" : "") + (entry.Note.Length > 0 ? " — " + entry.Note.Replace('\n', ' ') : ""),
                    Foreground = Chrome.SoftText, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            if (_nbImport.Added.Count > 5) panel.Children.Add(new TextBlock { Text = "… et " + (_nbImport.Added.Count - 5) + " autres lignes nouvelles.", Foreground = Chrome.SoftText, FontSize = 12 });
            shown = 0;
            foreach (var line in _nbImport.Rejected)
            {
                if (shown++ >= 8) break;
                panel.Children.Add(new TextBlock { Text = line, Foreground = Chrome.Warn, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            }
            if (_nbImport.Rejected.Count > 8) panel.Children.Add(new TextBlock { Text = "… et " + (_nbImport.Rejected.Count - 8) + " autres lignes écartées.", Foreground = Chrome.Warn, FontSize = 12 });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var can = _nbImport.Error == null && _nbImport.Added.Count + _nbImport.Updated.Count > 0;
            if (can)
            {
                var apply = Buttons.Text("Écrire au carnet", "Ajouter et mettre à jour ces lignes dans le carnet du projet", Buttons.Compact, Buttons.Look.Primary);
                apply.Tag = "notebook-import-apply";
                apply.Click += delegate { ApplyImport(); };
                buttons.Children.Add(apply);
            }
            var drop = Buttons.Text(can ? "Abandonner" : "Fermer", "Ne rien écrire", Buttons.Compact, Buttons.Look.Outline);
            drop.Tag = "notebook-import-drop";
            drop.Margin = new Thickness(can ? 6 : 0, 0, 0, 0);
            drop.Click += delegate { _nbImport = null; Rebuild(); };
            buttons.Children.Add(drop);
            panel.Children.Add(buttons);
            return new Border { Background = Chrome.AccentTint, Child = panel };
        }

        private void Export(IEnumerable<NotebookEntry> entries, string name)
        {
            RefreshNotebook();
            Save(ProofNotebook.ToCsv(entries), name);
        }

        private async void Save(string csv, string name)
        {
            var safe = new StringBuilder();
            foreach (var c in name) safe.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 || c == ' ' ? '-' : c);
            var path = await Ui.PickSaveFile(this, "Exporter le carnet", "Tableau CSV (*.csv)|*.csv", safe + ".csv");
            if (path == null) return;
            try
            {
                // Avec la marque UTF-8 : un tableur lit alors les accents.
                File.WriteAllText(path, csv, new UTF8Encoding(true));
                _status.Text = "Tableau écrit : " + Path.GetFileName(path) + ".";
            }
            catch (Exception error) { _status.Text = "Le tableau n'a pas pu être écrit : " + error.Message; }
        }

        // ------------------------------------------------------------ les auteurs des écrits

        private Control AuthorsPanel()
        {
            var panel = new StackPanel { Margin = new Thickness(18, 12, 18, 12), Tag = "notebook-authors-panel" };
            panel.Children.Add(new TextBlock
            {
                Text = "Un écrit sans nom ici a l'auteur de son livre, ou du projet. Le nom sert au filtre et à l'export du carnet par auteur.",
                Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
            });
            var project = _project;
            foreach (var item in Texts())
            {
                var itemRef = item;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,260"), Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(new TextBlock { Text = item.Title, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var inherited = project.AuthorOf(new BinderItem { Parent = item.Parent });
                var box = new TextBox { Text = item.Author ?? "", Watermark = inherited.Length > 0 ? inherited : "Auteur ou autrice", Tag = "notebook-author-box" };
                Avalonia.Automation.AutomationProperties.SetName(box, "Auteur ou autrice de « " + item.Title + " »");
                box.LostFocus += delegate
                {
                    var value = (box.Text ?? "").Trim();
                    if (value == (itemRef.Author ?? "")) return;
                    itemRef.Author = value;
                    if (Restored != null) Restored(true, false);
                    RefreshNotebook();
                };
                Grid.SetColumn(box, 1);
                row.Children.Add(box);
                panel.Children.Add(row);
            }
            return new Border { Background = Chrome.CardBg, Child = panel };
        }
    }
}
