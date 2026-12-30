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
                if (item.Kind == ItemKind.Text && item.Document != null && !item.IsDescendantOf(_project.Trash)) texts.Add(item);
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
            _correctionPage.BuildHost = delegate { return _editor.BuildBookHost(); };
            _correctionPage.StyleSheetOf = delegate { return _editor.BookStyles; };
            _correctionPage.Flush = FlushEditionTyping;
            _correctionPage.RuleName = EditorView.DismissedRuleName;
            _correctionPage.Teach = delegate(IList<string> words) { _dictionaryView.Teach(words); };
            _correctionPage.ItemChanged = delegate(BinderItem item) { MarkDirty(); };
            _correctionPage.RestoreSpot = delegate(BinderItem item, ProofSpot spot) { _editor.RestoreSpotFromPage(item, spot); };
            _correctionPage.Restored = delegate(bool project, bool settings)
            {
                if (project) MarkDirty();
                if (settings) AppSettings.Save();
                _editor.RefreshProofing();
            };
            _correctionPage.OpenAlert = OpenBookAlert;
            _correctionPage.EngineIssue = delegate { return _editor.BookContextIssue; };
            _correctionPage.SheetNames = delegate
            {
                var names = new List<string>();
                if (_project == null) return names;
                foreach (var item in _project.AllItems())
                    if (item.Kind == ItemKind.Sheet && !string.IsNullOrWhiteSpace(item.Title) && !item.IsDescendantOf(_project.Trash)) names.Add(item.Title.Trim());
                return names;
            };
            _editor.CorrectionSettingsRequested = ShowCorrection;
            _editor.WholeBookRequested = delegate { ShowCorrection(CorrectionPage.TabFindings); };
            _editor.UnknownNamesRequested = delegate { if (_project != null) ShowCorrection(CorrectionPage.TabNames); };
            _editor.DismissedRequested = delegate { ShowCorrection(CorrectionPage.TabDismissed); };
            _dictionaryView.UnknownWordsRequested = delegate { if (_project != null) ShowCorrection(CorrectionPage.TabNames); };
            _binder.CorrectionItem = _correctionItem;
            return _correctionPage;
        }

        /// <summary>Un passage de la page s'ouvre dans son écrit, sa fiche ouverte au panneau. Les alertes de
        /// l'éditeur arrivent après sa propre passe : la fiche s'ouvre dès qu'elle existe, trois secondes au plus.</summary>
        private void OpenBookAlert(BinderItem item, BookAlert alert)
        {
            if (item == null || alert == null) return;
            _binder.SelectItem(item.Id);
            if (_current != item) return;
            SetRightPanelPublic(RightPanel.Correction);
            var finding = alert.Finding;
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
