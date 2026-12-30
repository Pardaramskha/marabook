using System;
using Avalonia.Controls;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>LA PAGE « CORRECTION » dans la coquille (2.2.0, lot 1) : une page de la section Outils de la
    /// Pile, comme l'Atelier et les Relectures — un item synthétique, hors du projet. Le ruban de l'éditeur,
    /// le panneau de correction, les Préférences et l'ouverture rapide y mènent : un seul endroit.</summary>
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

        private static bool IsCorrectionItem(BinderItem item) { return item != null && item.IsCategory && item.CategoryKey == CorrectionKey; }

        internal CorrectionView CorrectionForProbe { get { return _correctionView; } }
        internal void ShowCorrection() { _binder.SelectItem(CorrectionItemId, true); }

        private Control BuildCorrectionView()
        {
            _correctionView = new CorrectionView { IsVisible = false };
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
            _editor.CorrectionSettingsRequested = ShowCorrection;
            _editor.WholeBookRequested = ShowCorrection; // la page du livre arrive au lot 5 : d'ici là, la page Correction
            // Le bandeau des noms inconnus ouvre l'ancienne revue des mots inconnus jusqu'au lot 5.
            _editor.UnknownNamesRequested = delegate { if (_project != null) _dictionaryView.ShowUnknownWords(); };
            _binder.CorrectionItem = _correctionItem;
            return _correctionView;
        }

        private void ShowCorrectionCore()
        {
            _editor.Clear();
            _sheetView.Clear();
            _correctionView.Load(_project);
            _correctionView.IsVisible = true;
        }
    }
}
