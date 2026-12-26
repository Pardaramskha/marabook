using Marabook.Persistence;

namespace Marabook.History
{
    /// <summary>Un import depuis un autre .plot (2.0.0, 04/12) : UNE action — tout ce qui est arrivé
    /// (éléments, styles, modèles, calendriers, mots, images, polices) repart d'un Ctrl+Z.</summary>
    public class PlotImportAction : IUndoableAction, IDestructiveUndo
    {
        public readonly PlotImport.Outcome Outcome;

        public PlotImportAction(PlotImport.Outcome outcome) { Outcome = outcome; }

        public string UndoWarning { get { return UndoWarnings.ForCreation(Outcome.Items); } }

        public void Do() { Outcome.Reapply(); }

        public void Undo() { Outcome.Revert(); }
    }
}
