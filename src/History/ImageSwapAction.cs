using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.History
{
    /// <summary>« Remplacer partout » et la mise à jour d'une image liée (lot E
    /// des images, 07/12/2026) comme UNE action d'historique : tous les usages
    /// d'une image du magasin passent à une autre, en un cran qui se défait.
    /// Comme le remplacement projet, son foyer est HistoryManager : la
    /// coquille, prévenue par Applied, recharge la vue ouverte si elle est
    /// touchée. Label dit ce qui s'est passé (« Image remplacée », « Image
    /// liée mise à jour »).</summary>
    public class ImageSwapAction : IUndoableAction
    {
        private readonly Project _project;
        private readonly ImageSwap _swap;

        public ImageSwapAction(Project project, ImageSwap swap, string label, string name)
        {
            _project = project;
            _swap = swap;
            Label = label;
            Name = name;
        }

        public string Label { get; private set; }
        /// <summary>Le nom de l'image, pour le dire.</summary>
        public string Name { get; private set; }
        public ImageSwap Swap { get { return _swap; } }
        public List<BinderItem> Items { get { return _swap.Items; } }
        public int Uses { get { return _swap.Uses; } }

        public bool Touches(BinderItem item) { return _swap.Touches(item); }

        public void Do() { _swap.Apply(_project, true); }

        public void Undo() { _swap.Apply(_project, false); }
    }
}
