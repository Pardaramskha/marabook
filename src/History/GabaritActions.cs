using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.History
{
    /// <summary>Une modification d'un gabarit de pages (2.1.0, 28/12, Rémi :
    /// « on ne peut pas annuler ») — une zone tapée, une police, un écart, un
    /// masquage, la pastille : l'état d'avant et celui d'après
    /// (GabaritFile.Capture).</summary>
    public class GabaritEditAction : IUndoableAction
    {
        private readonly BinderItem _item;
        private readonly string _before, _after;

        public GabaritEditAction(BinderItem item, string before, string after)
        {
            _item = item;
            _before = before;
            _after = after;
        }

        public BinderItem Item { get { return _item; } }
        public void Do() { GabaritFile.Restore(_item, _after); }
        public void Undo() { GabaritFile.Restore(_item, _before); }
    }
}
