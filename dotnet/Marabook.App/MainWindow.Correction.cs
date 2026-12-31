using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Threading;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>LA PAGE « CORRECTION » dans la coquille (2.2.0) : une page de la section Outils de la Pile,
    /// comme l'Atelier et les Relectures — un item synthétique, hors du projet. Elle porte tout le livre
    /// (Relevés, Noms inconnus, Écartés : lot 5) et ses réglages (lot 1). Le ruban de l'éditeur, le panneau
    /// de correction, le dictionnaire, les Préférences et l'ouverture rapide y mènent : un seul endroit.</summary>
    public partial class MainWindow
    {
        public const string CorrectionItemId = "correction-page";
        public const string CorrectionKey = "correction";
        private readonly BinderItem _correctionItem = new BinderItem
        {
            Id = CorrectionItemId,
            Kind = ItemKind.Category,
            CategoryKey = CorrectionKey,
            Title = "Correction",
            Icon = "svg:" + CorrectionView.Icon
        };
        private CorrectionView _correctionView;
        private CorrectionPage _correctionPage;
        private string _correctionTab; // l'onglet demandé par celui qui ouvre la page

        private static bool IsCorrectionItem(BinderItem item) { return item != null && item.IsCategory && item.CategoryKey == CorrectionKey; }

        internal CorrectionView CorrectionForProbe { get { return _correctionView; } }
        internal CorrectionPage CorrectionPageForProbe { get { return _correctionPage; } }

        /// <summary>Les réglages de correction.</summary>
        internal void ShowCorrection() { ShowCorrection(CorrectionPage.TabSettings); }

        /// <summary>La page Correction, sur cet onglet.</summary>
        internal void ShowCorrection(string tab)
        {
            _correctionTab = tab;
            if (_correctionPage != null && _correctionPage.IsVisible) { _correctionTab = null; _correctionPage.ShowTab(tab); return; }
            _binder.SelectItem(CorrectionItemId, true);
        }

        /// <summary>Les écrits que la page lit : ceux du projet actif s'il y en a un, sinon tous les écrits.</summary>
        private List<BinderItem> BookTexts()
        {
            var texts = new List<BinderItem>();
            if (_project == null) return texts;
            var scope = _project.ActiveScope() ?? _project.Category(Project.KeyWritings);
            if (scope == null) return texts;
            foreach (var item in _project.TextsIn(scope))
                if (item.Kind == ItemKind.Text && item.Document != null && !item.IsDescendantOf(_project.Trash) && !ProofScope.IsExcluded(item)) texts.Add(item);
            return texts;
        }

        private Control BuildCorrectionView()
        {
            _correctionView = new CorrectionView();
            _correctionView.ProofingChanged = delegate
            {
                _editor.RefreshProofing();
                ScheduleAchievementCheck(); // « Sur-stimulation »
            };
            _correctionView.ProjectChanged = delegate { if (_project != null) MarkDirty(); };
            _correctionView.AskName = delegate(string title, string initial)
            {
                return InputDialog.Ask(this, title, "Nom du profil :", initial, "Enregistrer");
            };
            _correctionPage = new CorrectionPage(_correctionView) { IsVisible = false };
            _correctionPage.Texts = BookTexts;
            WireCorrectionPage(_correctionPage);
            // La même page dans l'onglet « Correction » d'un Livre (31/12/2026), bornée à ce livre ; ses
            // réglages sont ceux de la page des Outils.
            WireCorrectionPage(_bookView.Correction);
            _bookView.Correction.SettingsRequested = ShowCorrection;
            _editor.CorrectionSettingsRequested = ShowCorrection;
            _editor.WholeBookRequested = delegate { ShowCorrection(CorrectionPage.TabFindings); };
            _editor.UnknownNamesRequested = delegate { if (_project != null) ShowCorrection(CorrectionPage.TabNames); };
            _editor.DismissedRequested = delegate { ShowCorrection(CorrectionPage.TabDismissed); };
            _dictionaryView.UnknownWordsRequested = delegate { if (_project != null) ShowCorrection(CorrectionPage.TabNames); };
            _binder.CorrectionItem = _correctionItem;
            return _correctionPage;
        }

        /// <summary>Ce que la coquille fournit à une page Correction — celle des Outils, celle d'un Livre.</summary>
        private void WireCorrectionPage(CorrectionPage page)
        {
            page.BuildHost = delegate { return _editor.BuildBookHost(); };
            page.StyleSheetOf = delegate { return _editor.BookStyles; };
            page.Flush = FlushEditionTyping;
            page.RuleName = EditorView.DismissedRuleName;
            page.Teach = delegate(IList<string> words) { _dictionaryView.Teach(words); };
            page.ItemChanged = delegate(BinderItem item) { MarkDirty(); };
            page.RestoreSpot = delegate(BinderItem item, ProofSpot spot) { _editor.RestoreSpotFromPage(item, spot); };
            page.Restored = delegate(bool project, bool settings)
            {
                if (project) MarkDirty();
                if (settings) AppSettings.Save();
                _editor.RefreshProofing();
            };
            page.OpenAlert = OpenBookAlert;
            page.EngineIssue = delegate { return _editor.BookContextIssue; };
            page.SheetNames = delegate
            {
                var names = new List<string>();
                if (_project == null) return names;
                foreach (var item in _project.AllItems())
                    if (item.Kind == ItemKind.Sheet && !string.IsNullOrWhiteSpace(item.Title) && !item.IsDescendantOf(_project.Trash)) names.Add(item.Title.Trim());
                return names;
            };
        }

        /// <summary>Un passage de la page s'ouvre dans son écrit, sa fiche ouverte au panneau. Les alertes de
        /// l'éditeur arrivent après sa propre passe : la fiche s'ouvre dès qu'elle existe, trois secondes au plus.</summary>
        private void OpenBookAlert(BinderItem item, BookAlert alert)
        {
            if (item == null || alert == null) return;
            var finding = alert.Finding;
            // EN VUE SCINDÉE d'abord (31/12/2026, Rémi) : la page reste à gauche, l'écrit s'ouvre à droite sur
            // son passage — on corrige sans quitter les relevés. Trop à l'étroit pour deux moitiés lisibles :
            // un nouvel onglet ; sans onglets, l'écrit prend la place, comme avant.
            if (CorrectionSplitFits() && OpenSplit(item))
            {
                Ui.Post(DispatcherPriority.Background, delegate
                {
                    if (SplitOpen && ReferenceEquals(SplitItem, item)) _split.ShowRange(finding.ParagraphIndex, finding.Start, finding.Start + finding.Length);
                });
                return;
            }
            if (TabsOn() && _tabs.CanOpen) OpenInNewTab(item);
            else _binder.SelectItem(item.Id);
            if (_current != item) return;
            SetRightPanelPublic(RightPanel.Correction);
            var tries = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate
            {
                tries++;
                if (_current != item || tries > 20 || _editor.ShowBookAlert(finding.ParagraphIndex, finding.Start, finding.Length, finding.RuleId)) timer.Stop();
            };
            Ui.Post(DispatcherPriority.Background, delegate
            {
                if (_current != item) return;
                if (!_editor.ShowBookAlert(finding.ParagraphIndex, finding.Start, finding.Length, finding.RuleId)) timer.Start();
            });
        }

        /// <summary>En deçà, deux moitiés ne se lisent plus : la page Correction a sa colonne et ses passages,
        /// l'écrit sa page.</summary>
        internal const double CorrectionSplitMinWidth = 1200;
        /// <summary>La sonde force la réponse (une fenêtre de sonde n'a pas la largeur d'un écran).</summary>
        internal bool? CorrectionSplitForced;

        private bool CorrectionSplitFits()
        {
            if (CorrectionSplitForced.HasValue) return CorrectionSplitForced.Value;
            return _splitGrid != null && _splitGrid.Bounds.Width >= CorrectionSplitMinWidth;
        }

        // L'écrit corrigé dans le volet : la page Correction montrée à gauche relit le livre à la pause.
        private DispatcherTimer _correctionReread;

        private void CorrectionRereadLater()
        {
            var page = _correctionPage != null && _correctionPage.IsVisible ? _correctionPage
                : _bookView != null && _bookView.IsVisible && _bookView.Correction.IsEffectivelyVisible ? _bookView.Correction : null;
            if (page == null) return;
            if (_correctionReread == null)
            {
                _correctionReread = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                _correctionReread.Tick += delegate
                {
                    _correctionReread.Stop();
                    var shown = _correctionPage != null && _correctionPage.IsVisible ? _correctionPage
                        : _bookView != null && _bookView.IsVisible && _bookView.Correction.IsEffectivelyVisible ? _bookView.Correction : null;
                    if (shown == null || !SplitOpen) return;
                    _split.Commit();
                    shown.Analyze();
                };
            }
            _correctionReread.Stop();
            _correctionReread.Start();
        }

        private void ShowCorrectionCore()
        {
            _editor.Clear();
            _sheetView.Clear();
            var tab = _correctionTab;
            _correctionTab = null;
            _correctionPage.IsVisible = true;
            if (tab != null) _correctionPage.ShowTab(tab, false);
            _correctionPage.Load(_project);
        }
    }
}
