using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.History;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>La SÉLECTION MULTIPLE (1.0.3) : Ctrl+clic sur les tuiles d'un
    /// tableau, de la bibliothèque de fiches ou dans la Pile. Le Général du
    /// rail change alors de visage — plus les champs d'UN élément, mais des
    /// actions en lot : couleur des tuiles, couleur des icônes, icône,
    /// gabarit et pages extra (livre), dupliquer, corbeille, catégorie
    /// (fiches). Le clic droit sur la sélection offre les mêmes entrées.
    /// Chaque lot est UNE étape d'annulation (CompositeAction).</summary>
    public partial class MainWindow
    {
        private List<BinderItem> _inspectedGroup; // ≥ 2 éléments, sinon null
        private StackPanel _batchSection;

        /// <summary>Une entrée du lot : son libellé, ce qu'elle fait (une
        /// action, ou un sous-menu à remplir).</summary>
        private sealed class BatchEntry
        {
            public string Label;
            public Action Run;
            public Action<ItemsControl> Fill;
            public IBrush Foreground;
            /// <summary>Le groupe de l'entrée (22/11) : le menu de la sélection suit la nomenclature du clic
            /// droit d'un élément — exporter (2), gestes (4), identité (5), fin (6) —, un filet entre deux groupes.</summary>
            public int Group;
        }

        /// <summary>La sélection d'une vue a changé : à partir de deux
        /// éléments, le Général passe en mode lot (et s'ouvre s'il était
        /// replié) ; en dessous, il revient à l'élément.</summary>
        private void InspectGroup(List<BinderItem> items)
        {
            _inspectedGroup = items != null && items.Count > 1 ? new List<BinderItem>(items) : null;
            if (_inspectedGroup != null && AppSettings.RightPanel == RightPanel.None)
                SetRightPanel(RightPanel.Inspector);
            UpdateInspector();
        }

        private StackPanel BuildBatchSection()
        {
            _batchSection = new StackPanel { IsVisible = false, Margin = new Thickness(0, 0, 0, 10) };
            return _batchSection;
        }

        /// <summary>Le Général en mode lot : le compte, la nature commune, un
        /// bouton par action applicable.</summary>
        private void ShowBatchInspector(List<BinderItem> items)
        {
            _inspTitle.Text = items.Count + " éléments sélectionnés";
            _inspKind.Text = BatchKindLabel(items);
            _homeStartSection.IsVisible = false;
            _inspTitle.IsVisible = true;
            _inspKind.IsVisible = true;
            _inspPlanLink.IsVisible = false;
            _statusSection.IsVisible = false;
            _planSection.IsVisible = false;
            _presenceSection.IsVisible = false;
            SetInspectorFieldVisibility(false, false);
            _progressSection.IsVisible = false;
            _statsSection.IsVisible = false;
            _linksLabel.IsVisible = false;
            _linksPanel.IsVisible = false;
            _inspDates.IsVisible = false;
            _batchSection.Children.Clear();
            foreach (var entry in BatchEntries(items))
            {
                var e = entry;
                var button = Buttons.Text(e.Label, null, Buttons.Bar, Buttons.Look.Outline);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                button.Margin = new Thickness(0, 0, 0, 6);
                if (e.Foreground != null) button.Foreground = e.Foreground;
                button.Click += delegate
                {
                    if (e.Fill == null) { e.Run(); return; }
                    var menu = new ContextMenu();
                    e.Fill(menu);
                    menu.PlacementTarget = button;
                    menu.Placement = PlacementMode.Bottom;
                    Ui.ShowMenu(menu, button);
                };
                _batchSection.Children.Add(button);
            }
            _batchSection.IsVisible = true;
        }

        /// <summary>Le menu du clic droit sur une sélection multiple : les
        /// mêmes entrées que le Général en mode lot.</summary>
        private ContextMenu BuildBatchMenu(List<BinderItem> items)
        {
            if (items == null || items.Count < 2) return null;
            var menu = new ContextMenu();
            var lastGroup = -1;
            foreach (var entry in BatchEntries(items))
            {
                var e = entry;
                if (menu.Items.Count > 0 && e.Group != lastGroup) menu.Items.Add(new Separator());
                lastGroup = e.Group;
                var item = new MenuItem { Header = e.Label };
                if (e.Foreground != null) item.Foreground = e.Foreground;
                if (e.Fill != null) e.Fill(item);
                else item.Click += delegate { e.Run(); };
                menu.Items.Add(item);
            }
            return menu;
        }

        /// <summary>« Appliquer le gabarit du livre » en lot (09/10) : la mise
        /// en page de chaque écrit suit le gabarit intérieur de son livre —
        /// le geste de la carte (icône orange), pour toute la sélection.</summary>
        private void BatchApplyBookLayout(List<BinderItem> targets)
        {
            var changed = 0;
            foreach (var item in targets)
            {
                var book = item.EnclosingBook();
                if (item.Kind != ItemKind.Text || book == null || book.Book == null || book.Book.Template == null) continue;
                if (item.Page == null) item.Page = book.Book.Template.Clone();
                else item.Page.ApplyLayout(book.Book.Template);
                _pageCountCache.Remove(item.Id);
                changed++;
            }
            if (changed == 0) return;
            MarkDirty();
            _binder.Rebuild();
            if (_current != null && _current.Kind == ItemKind.Book) _bookView.Load(_current, _history, _project);
        }

        /// <summary>Sonde (09/10) : les libellés des actions groupées.</summary>
        internal List<string> BatchLabelsForProbe(List<BinderItem> items)
        {
            var labels = new List<string>();
            foreach (var entry in BatchEntries(items)) labels.Add(entry.Label);
            return labels;
        }

        private static string BatchKindLabel(List<BinderItem> items)
        {
            var kinds = new HashSet<ItemKind>();
            foreach (var item in items) kinds.Add(item.Kind);
            if (kinds.Count != 1) return "Sélection multiple";
            switch (items[0].Kind)
            {
                case ItemKind.Text: return "Écrits";
                case ItemKind.Sheet: return "Fiches";
                case ItemKind.Book: return "Livres";
                case ItemKind.Folder: return "Dossiers";
                case ItemKind.Media: return "Documents";
                case ItemKind.PageTemplate: return "Gabarits de pages";
                case ItemKind.Plan: return "Plans";
                case ItemKind.MindMap: return "Cartes mentales";
                case ItemKind.Timeline: return "Frises";
                case ItemKind.Map: return "Cartes";
                default: return "Sélection multiple";
            }
        }

        private static bool All(List<BinderItem> items, Predicate<BinderItem> test)
        {
            foreach (var item in items) if (!test(item)) return false;
            return true;
        }

        private List<BatchEntry> BatchEntries(List<BinderItem> items)
        {
            var entries = new List<BatchEntry>();
            var targets = new List<BinderItem>(items);
            targets.RemoveAll(delegate(BinderItem i) { return i == null || i.IsCategory || i.IsOutOfBook; });
            if (targets.Count == 0) return entries;
            var inTrash = All(targets, delegate(BinderItem i) { return i.RootCategory().CategoryKey == Project.KeyTrash; });
            if (!inTrash)
            {
                // L'ordre du clic droit d'un élément (22/11) : exporter, les gestes, l'identité, la fin.
                var scope = new List<string>();
                foreach (var target in targets) foreach (var id in ScopeOf(target)) if (!scope.Contains(id)) scope.Add(id);
                if (scope.Count > 0)
                    entries.Add(new BatchEntry { Group = 2, Label = "Exporter…", Run = delegate { OpenExportManager(scope, null); } }); // le gestionnaire d'export, la sélection cochée
                // « Envoyer en relecture… » (02/12) : plusieurs écrits choisis dans la Pile ou sur le Tableau partent ensemble.
                if (All(targets, delegate(BinderItem i) { return i.Kind == ItemKind.Text && i.RootCategory() != null && i.RootCategory().CategoryKey == Project.KeyWritings; }))
                    entries.Add(new BatchEntry { Group = 2, Label = "Envoyer en relecture…", Run = async delegate { await SendToReview(new List<BinderItem>(targets)); } });
                var bookTexts = All(targets, delegate(BinderItem i) { return i.Kind == ItemKind.Text && i.EnclosingBook() != null; });
                // Le profil (1.1.0) peut cacher les gabarits et les pages extra.
                if (bookTexts && Profiles.Enabled(Profiles.BookFormat))
                {
                    entries.Add(new BatchEntry { Group = 4, Label = "Appliquer un gabarit…", Run = delegate { ApplyPageTemplateTo(targets); } });
                    entries.Add(new BatchEntry { Group = 4, Label = "Appliquer le gabarit du livre", Run = delegate { BatchApplyBookLayout(targets); } }); // la mise en page du livre
                }
                if (bookTexts && Profiles.Enabled(Profiles.BookExtraPages))
                {
                    entries.Add(new BatchEntry { Group = 4, Label = "Chapitrage & Pagination…", Run = delegate { OpenChaptering(targets); } }); // remplace « Marquer comme pages extra » (02/12)
                }
                if (All(targets, delegate(BinderItem i) { return i.Kind == ItemKind.Sheet; }) && _project != null)
                {
                    var commonCategory = Common(targets, delegate(BinderItem i) { return i.CategoryId; });
                    entries.Add(new BatchEntry
                    {
                        Group = 4,
                        Label = "Changer de catégorie",
                        Fill = delegate(ItemsControl target)
                        {
                            foreach (var category in _project.SheetCategories)
                            {
                                var categoryRef = category;
                                var entry = new MenuItem { Header = category.Name, IsChecked = commonCategory == category.Id };
                                entry.Click += delegate { BatchCategory(targets, categoryRef.Id); };
                                target.Items.Add(entry);
                            }
                        }
                    });
                }
                // L'identité : une sélection n'a pas de fenêtre « Tuile » (pas d'image commune) — la couleur
                // des tuiles et celle des icônes restent deux nuanciers ; « Icône… » choisit l'icône et sa couleur.
                entries.Add(new BatchEntry
                {
                    Group = 5,
                    Label = "Couleur des tuiles",
                    Fill = delegate(ItemsControl target) { ColorMenus.Fill(target, this, _project, Common(targets, delegate(BinderItem i) { return i.CardColor; }), delegate(string value) { BatchColor(targets, value); }); }
                });
                entries.Add(new BatchEntry
                {
                    Group = 5,
                    Label = "Couleur des icônes",
                    Fill = delegate(ItemsControl target) { ColorMenus.Fill(target, this, _project, null, delegate(string value) { BatchIconColor(targets, value); }); }
                });
                entries.Add(new BatchEntry { Group = 5, Label = "Icône…", Run = delegate { BatchIcon(targets); } });
                if (All(targets, delegate(BinderItem i) { return i.Kind == ItemKind.Text || i.Kind == ItemKind.Sheet || i.Kind == ItemKind.PageTemplate; }))
                    entries.Add(new BatchEntry { Group = 6, Label = "Dupliquer", Run = delegate { BatchDuplicate(targets); } });
                entries.Add(new BatchEntry
                {
                    Group = 6,
                    Label = "Envoyer à la corbeille",
                    Foreground = BinderView.SoftDeleteInk,
                    Run = delegate { TrashMany(targets); }
                });
            }
            else
            {
                entries.Add(new BatchEntry
                {
                    Group = 6,
                    Label = "Supprimer définitivement",
                    Foreground = BinderView.HardDeleteInk,
                    Run = delegate { HardDeleteMany(targets); }
                });
            }
            return entries;
        }

        /// <summary>La valeur commune à tous (null si elle diffère).</summary>
        private static string Common(List<BinderItem> items, Func<BinderItem, string> read)
        {
            string value = null;
            var first = true;
            foreach (var item in items)
            {
                var v = read(item);
                if (first) { value = v; first = false; }
                else if (v != value) return null;
            }
            return value;
        }

        // ------------------------------------------------------------ les lots

        private void RunBatch(IUndoableAction action)
        {
            _history.Run(action);
            AfterBatch();
        }

        /// <summary>Après un lot : tout ce qui montre ces éléments se redessine ;
        /// la sélection reste (le Général en mode lot aussi).</summary>
        private void AfterBatch()
        {
            MarkDirty();
            RefreshOpenCorkboards();
            if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
            UpdateInspector();
            UpdateStats();
        }

        private void BatchColor(List<BinderItem> items, string value)
        {
            var actions = new List<IUndoableAction>();
            foreach (var item in items)
                if (item.CardColor != value) actions.Add(new ChangeColorAction(item, value));
            if (actions.Count > 0) RunBatch(new CompositeAction(actions));
        }

        /// <summary>L'icône teintée de la couleur (la règle du sous-menu de
        /// la Pile) ; inchangée pour une icône fichier ou glyphe.</summary>
        private static string TintedIcon(BinderItem item, string value)
        {
            var current = item.Icon;
            string name = null;
            if (current == null) name = ItemIcons.DefaultSvg(item);
            else if (current.StartsWith("svg:", StringComparison.Ordinal))
            {
                var token = current.Substring(4);
                var colon = token.IndexOf(':');
                name = colon < 0 ? token : token.Substring(0, colon);
            }
            if (name == null) return current;
            return value == null ? (current == null ? null : "svg:" + name) : "svg:" + name + ":" + value;
        }

        private void BatchIconColor(List<BinderItem> items, string value)
        {
            var actions = new List<IUndoableAction>();
            foreach (var item in items)
            {
                var icon = TintedIcon(item, value);
                if (icon != item.Icon) actions.Add(new ChangeIconAction(item, icon));
            }
            if (actions.Count > 0) RunBatch(new CompositeAction(actions));
        }

        private async void BatchIcon(List<BinderItem> items)
        {
            var chosen = await IconPickerDialog.Ask(this);
            if (chosen == null) return;
            var icon = chosen.Length == 0 ? null : chosen;
            var actions = new List<IUndoableAction>();
            foreach (var item in items)
                if (icon != item.Icon) actions.Add(new ChangeIconAction(item, icon));
            if (actions.Count > 0) RunBatch(new CompositeAction(actions));
        }

        /// <summary>« CHAPITRAGE &amp; PAGINATION… » (02/12/2026, Rémi) : la fenêtre des réglages d'un écrit de
        /// livre — ou de plusieurs — puis leur pose, en UNE action annulable. Tout ce qui en dépend suit :
        /// les folios (le cache des pages), la Pile (icône « hors chapitre »), l'écrit ouvert (son folio
        /// paraît ou s'efface), le tableau du livre et ses statistiques.</summary>
        private async void OpenChaptering(List<BinderItem> items)
        {
            if (items == null || _project == null) return;
            var targets = items.FindAll(delegate(BinderItem each) { return each != null && each.Kind == ItemKind.Text && each.EnclosingBook() != null; });
            if (targets.Count == 0) return;
            var wanted = await ChapteringDialog.Ask(this, targets);
            if (wanted == null) return;
            var actions = new List<IUndoableAction>();
            var shell = this;
            // La fenêtre rend les écrits MODIFIÉS — ceux visés, ou d'autres du livre gagnés par sa liste.
            foreach (var pair in wanted)
            {
                var target = pair.Key;
                var before = Chaptering.Of(target);
                var after = pair.Value;
                if (after.Equals(before)) continue;
                actions.Add(new DelegateAction(
                    delegate { after.ApplyTo(target); shell.ChapteringChanged(target); },
                    delegate { before.ApplyTo(target); shell.ChapteringChanged(target); }));
            }
            if (actions.Count == 0) return;
            RunBatch(new CompositeAction(actions));
            _binder.Rebuild();
            RefreshOpenCorkboards();
            if (_current != null && _current.Kind == ItemKind.Book) _bookView.Load(_current, _history, _project);
        }

        internal void OpenChapteringForProbe(List<BinderItem> items) { OpenChaptering(items); }

        /// <summary>Le chapitrage d'un écrit vient de changer (pose, annulation, rétablissement).</summary>
        private void ChapteringChanged(BinderItem target)
        {
            _pageCountCache.Clear();
            MarkDirty();
            if (_current == target && _editor.ShowsItem(target))
            {
                _editor.FolioOffset = ComputeFolioOffset(target);
                _editor.ApplyPageSetup(target.Page ?? _project.Page);
                _editor.LoadItem(target);
            }
            else if (_current != null && _current.Kind == ItemKind.Text && _current.EnclosingBook() == target.EnclosingBook())
                _editor.FolioOffset = ComputeFolioOffset(_current); // un écrit d'avant sort de la pagination : le folio de celui qu'on lit suit
        }

        /// <summary>Chaque copie juste après son original : l'index se
        /// calcule au moment d'insérer (après les copies déjà posées), appliqué
        /// au fil de l'eau puis poussé en une étape.</summary>
        private void BatchDuplicate(List<BinderItem> items)
        {
            var actions = new List<IUndoableAction>();
            foreach (var item in items)
            {
                if (item.Parent == null) continue;
                var copy = item.Duplicate();
                var action = new AddItemAction(item.Parent, copy, item.Parent.Children.IndexOf(item) + 1);
                action.Do();
                actions.Add(action);
            }
            if (actions.Count == 0) return;
            _history.Push(new CompositeAction(actions));
            AfterBatch();
        }

        private void BatchCategory(List<BinderItem> items, string categoryId)
        {
            var actions = new List<IUndoableAction>();
            foreach (var item in items)
            {
                if (item.CategoryId == categoryId) continue;
                var target = item;
                var was = target.CategoryId;
                actions.Add(new DelegateAction(delegate { target.CategoryId = categoryId; }, delegate { target.CategoryId = was; }));
            }
            if (actions.Count > 0) RunBatch(new CompositeAction(actions));
        }

        private async void TrashMany(List<BinderItem> items)
        {
            if (items == null || items.Count == 0) return;
            // Un conteneur dans le lot se NOMME (21/11) : c'est lui qui emporte le plus.
            var containers = new List<string>();
            foreach (var item in items)
                if (item != null && item.Children.Count > 0 && containers.Count < 4) containers.Add("« " + item.Title + " »");
            var answer = await MessageDialog.Show(this,
                (items.Count == 1 ? "Envoyer « " + items[0].Title + " » à la corbeille ?" : "Envoyer ces " + items.Count + " éléments à la corbeille ?")
                + (containers.Count > 0 ? "\n" + string.Join(", ", containers.ToArray()) + (containers.Count == 1 ? " part" : " partent") + " avec tout ce qu'" + (containers.Count == 1 ? "il contient." : "ils contiennent.") : items.Count == 1 ? "" : "\nLeur contenu part avec."),
                AppName, MessageButtons.YesNo, MessageIcon.Question);
            if (answer != MessageResult.Yes) return;
            var action = new TrashManyAction(_project.Trash, items);
            if (action.Count == 0) return;
            _inspectedGroup = null;
            _corkboard.ClearSelection();
            _bookView.ClearSelection();
            _sheetLibrary.ClearSelection();
            _binder.ClearMultiSelection();
            RunBatch(action);
        }

        /// <summary>Depuis la corbeille : définitif, annulable tout de même
        /// (les éléments reviennent dans la corbeille).</summary>
        private async void HardDeleteMany(List<BinderItem> items)
        {
            var answer = await MessageDialog.Show(this,
                "Supprimer définitivement ces " + items.Count + " éléments ?",
                AppName, MessageButtons.YesNo, MessageIcon.Warning);
            if (answer != MessageResult.Yes) return;
            var trash = _project.Trash;
            var slots = new List<KeyValuePair<BinderItem, int>>();
            foreach (var item in items)
                if (item.Parent == trash) slots.Add(new KeyValuePair<BinderItem, int>(item, trash.Children.IndexOf(item)));
            if (slots.Count == 0) return;
            slots.Sort(delegate(KeyValuePair<BinderItem, int> a, KeyValuePair<BinderItem, int> b) { return a.Value.CompareTo(b.Value); });
            // « Terre brûlée » / « Masochiste » : ce qui part vraiment, descendants
            // compris (comme Vider la corbeille).
            var gone = new List<BinderItem>();
            foreach (var slot in slots) gone.Add(slot.Key);
            AppSettings.PermanentlyDeleted += Achievements.CountAll(gone);
            _inspectedGroup = null;
            _corkboard.ClearSelection();
            _bookView.ClearSelection();
            _sheetLibrary.ClearSelection();
            _binder.ClearMultiSelection();
            RunBatch(new DelegateAction(
                delegate { foreach (var slot in slots) trash.Children.Remove(slot.Key); },
                delegate
                {
                    foreach (var slot in slots)
                    {
                        slot.Key.Parent = trash;
                        trash.Children.Insert(Math.Min(slot.Value, trash.Children.Count), slot.Key);
                    }
                }));
        }
    }
}
