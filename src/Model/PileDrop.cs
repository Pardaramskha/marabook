using System;

namespace Marabook.Model
{
    /// <summary>OÙ TOMBE UN ÉLÉMENT GLISSÉ DANS LA PILE (28/12/2026, Rémi :
    /// « dans un enchaînement de dossiers / parties, on ne peut pas déplacer
    /// un écrit ENTRE ces dossiers — ça veut systématiquement le mettre dans
    /// un dossier »). Avant, un conteneur avalait tout dépôt, et une ligne
    /// ordinaire ne recevait qu'APRÈS elle. Désormais la hauteur du pointeur
    /// dans la ligne décide : le bord haut insère avant, le bord bas insère
    /// après, le milieu d'un conteneur range dedans. La règle est pure — la
    /// Pile (BinderView) l'applique, les tests la tiennent.</summary>
    public static class PileDrop
    {
        public enum Zone
        {
            Before, // frère, juste avant la ligne visée
            Inside, // enfant de la ligne visée (en queue)
            After   // frère, juste après la ligne visée
        }

        /// <summary>La part de la hauteur d'un conteneur, en haut et en bas,
        /// qui insère à côté de lui au lieu de ranger dedans.</summary>
        public const double EdgeShare = 0.28;

        /// <summary>La zone d'un dépôt. <paramref name="y"/> : le pointeur
        /// depuis le haut de la ligne ; <paramref name="container"/> : la
        /// ligne range des enfants (dossier, partie, livre) ;
        /// <paramref name="root"/> : une racine de la Pile, qui n'a pas de
        /// frères ; <paramref name="open"/> : le conteneur est déplié sur des
        /// enfants — le filet sous sa ligne tombe alors DANS lui, pas après ;
        /// <paramref name="nest"/> : Ctrl (ou ⌘) force l'imbrication.</summary>
        public static Zone ZoneOf(double y, double height, bool container, bool root, bool open, bool nest)
        {
            if (root) return Zone.Inside;
            if (nest && container) return Zone.Inside;
            if (height <= 0) return container ? Zone.Inside : Zone.After;
            var share = Math.Max(0, Math.Min(1, y / height));
            if (!container) return share < 0.5 ? Zone.Before : Zone.After;
            if (share < EdgeShare) return Zone.Before;
            if (share > 1 - EdgeShare) return open ? Zone.Inside : Zone.After;
            return Zone.Inside;
        }

        /// <summary>Le parent qui reçoit, selon la zone.</summary>
        public static BinderItem ParentFor(BinderItem target, Zone zone)
        {
            if (target == null) return null;
            return zone == Zone.Inside ? target : target.Parent;
        }

        /// <summary>L'index d'insertion dans le parent qui reçoit, tel que
        /// MoveItemAction l'attend (compté APRÈS le retrait de l'élément
        /// déplacé s'il vient du même parent) ; -1 = en queue.</summary>
        public static int IndexFor(BinderItem dragged, BinderItem target, Zone zone)
        {
            if (zone == Zone.Inside || target == null || target.Parent == null) return -1;
            var parent = target.Parent;
            var index = parent.Children.IndexOf(target) + (zone == Zone.After ? 1 : 0);
            var old = dragged != null && dragged.Parent == parent ? parent.Children.IndexOf(dragged) : -1;
            if (old >= 0 && old < index) index--;
            return index;
        }
    }
}
