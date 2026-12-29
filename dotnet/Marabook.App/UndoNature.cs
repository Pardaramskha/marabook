using Marabook.History;

namespace Marabook
{
    /// <summary>LA NATURE D'UNE ACTION DE L'HISTORIQUE (30/11, Rémi) : ce que
    /// la notification d'un Ctrl+Z en dit — « Annulé : Suppression »,
    /// « Rétabli : Renommage »… L'historique du projet (la Pile, les fiches,
    /// les frises, les cartes) ne porte pas de libellé : il se lit au type de
    /// l'action. Une action inconnue se dit quand même, en termes généraux —
    /// jamais un Ctrl+Z muet sur autre chose que du texte.</summary>
    public static class UndoNature
    {
        public static string Of(IUndoableAction action)
        {
            if (action == null) return null;
            var composite = action as CompositeAction;
            if (composite != null)
            {
                var first = Of(composite.First) ?? "Modification du projet";
                return composite.Count > 1 ? first + " (" + composite.Count + " éléments)" : first;
            }
            if (action is DeleteToTrashAction || action is TrashManyAction) return "Suppression (mise à la corbeille)";
            if (action is EmptyTrashAction) return "Vidage de la corbeille";
            if (action is AddItemAction || action is AddItemsAction) return "Création d'un élément";
            if (action is PlotImportAction) return "Import depuis un .plot";
            if (action is RenameItemAction) return "Renommage";
            if (action is MoveItemAction) return "Déplacement dans la Pile";
            if (action is SortChildrenAction) return "Tri du dossier";
            if (action is BreakFolderAction) return "Dossier défait";
            if (action is PinItemAction) return "Épingle";
            if (action is ChangeColorAction) return "Couleur de l'élément";
            if (action is ChangeIconAction) return "Icône de l'élément";
            if (action is ChangeImageAction) return "Image de l'élément";
            if (action is BookOptionsAction) return "Options du livre";
            if (action is ReplaceInProjectAction) return "Remplacement dans le projet";
            if (action is ReplaceDocumentAction) return "Texte d'un écrit";
            if (action is RestoreSnapshotAction) return "Restauration d'une version";
            if (action is RestoreParagraphAction) return "Restauration d'un paragraphe";
            if (action is SceneEditAction) return "Fiche de scène";
            if (action is SheetStructureAction) return "Modèles et catégories de fiches";
            if (action is SheetEditAction) return "Fiche";
            if (action is TimelineEditAction) return "Frise";
            if (action is TimeSystemEditAction) return "Système de temps";
            if (action is WorldsEditAction) return "Mondes";
            if (action is MapEditAction) return "Carte";
            if (action is GabaritEditAction) return "Gabarit de pages";
            return "Modification du projet";
        }
    }
}
