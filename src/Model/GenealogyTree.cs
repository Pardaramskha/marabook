using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>Un nœud de l'arbre généalogique : le personnage lui-même, l'une
    /// de ses relations, ou (1.1.1) une personne trouvée PAR REBOND — le père
    /// déclaré sur la fiche du grand-père devient l'arrière-grand-père du
    /// personnage. Chaque nœud connaît ses parents (les clés des nœuds qui le
    /// déclarent comme enfant, ou qu'il déclare comme parents) : c'est ce qui
    /// permet de faire descendre la branche de chaque fratrie du milieu de SES
    /// deux parents, et non du parent commun à toutes.</summary>
    public class GenealogyNode
    {
        public string Key = "";       // l'id de la fiche liée, ou « libre:<id de la relation> » pour un nom libre
        public string Label = "";
        public string Kind = "";      // la nature affichée : déclarée (canonisée) ou déduite (« Arrière-grand-père », « Père d'Abel »)
        public string TargetId;       // fiche liée (cliquable), null = nom libre
        public int Generation;        // 0 = la génération du personnage
        public RelationLane Lane;
        public bool IsSelf;
        public char Gender = 'n';     // le genre de la fiche liée, sinon celui de la nature par laquelle on l'a atteint
        public string ImageId;        // la photo de la fiche liée (1.1.1 : au-dessus du nom)
        public bool Inferred;         // trouvé par rebond, pas déclaré par la fiche du personnage
        public string ViaKey;         // le nœud par lequel on l'a atteint (null pour le personnage)
        public string Family = "";    // la famille de la nature dans le schéma (parent, child, sibling…) ; "" pour une nature libre
        public bool Lineal;           // en ligne directe : ascendant d'ascendant, descendant de descendant
        public bool Placeholder;      // une étape manquante de la ligne directe (« ??? », 1.1.1) : aucune fiche, aucun nom
        public int Depth;             // le nombre de rebonds depuis le personnage
        public List<string> ParentKeys = new List<string>();
        public List<string> PartnerKeys = new List<string>();
        public List<string> SiblingKeys = new List<string>();
        /// <summary>Les liens DU MÊME NIVEAU (2.0.0) : la clé de l'autre nœud → la
        /// famille de la relation (« spouse », « amant », « ex », « sibling »,
        /// « cousin »…) — c'est elle qui donne sa couleur au trait.</summary>
        public Dictionary<string, string> PeerFamilies = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary>Un lien du même niveau entre deux nœuds de l'arbre (2.0.0) : un
    /// couple (époux, amoureux, amants, ex), une fratrie, des cousins… Family
    /// est la famille du schéma ; Partner dit si c'est un lien de couple.</summary>
    public class GenealogyBond
    {
        public GenealogyNode A, B;
        public string Family = "";
        public bool Partner;
    }

    /// <summary>La nature d'un nœud pour le code couleur de la vue (1.1.1) :
    /// la ligne directe, la fratrie, les conjoints, les collatéraux (oncles,
    /// cousins, neveux, alliés), l'étape manquante, les natures libres.</summary>
    public enum GenealogyNature { Self, Direct, Sibling, Partner, Collateral, Missing, Other }

    /// <summary>Une rangée de l'arbre : une génération, ses nœuds dans l'ordre
    /// de dessin (les enfants d'un même couple côte à côte, sous leurs parents ;
    /// les partenaires collés à leur partenaire).</summary>
    public class GenealogyRow
    {
        public int Generation;
        public List<GenealogyNode> Nodes = new List<GenealogyNode>();
    }

    /// <summary>Un couple (ou un parent seul, ou un groupe de parents présumés)
    /// et les enfants qu'il a en commun : le trait d'union, la branche qui
    /// descend du milieu, le bus et les pieds de la vue.</summary>
    public class GenealogyCouple
    {
        public List<GenealogyNode> Parents = new List<GenealogyNode>();
        public List<GenealogyNode> Children = new List<GenealogyNode>();
        public bool WithSelf;         // le personnage est l'un des parents : trait double
    }

    /// <summary>L'arbre d'une fiche (batch 36 ; familles élargies 1.1.1) : le
    /// personnage au centre, ses relations réparties par génération, et les
    /// personnes que les fiches liées déclarent à leur tour (parents de
    /// parents, enfants de la fratrie, parents de la fratrie — le demi-frère
    /// amène son autre parent), jusqu'à MaxDepth rebonds. Depuis la 2.0.0
    /// (21/12, Rémi), TOUTES les relations généalogiques des fiches liées
    /// entrent dans l'arbre : Keira est la fille de Zoé, Zoé est l'ex de
    /// Judith — Judith figure dans l'arbre de Keira, marquée « relation
    /// étendue » (Inferred) puisque la fiche de Keira n'en dit rien. Seules
    /// les natures libres (Mentor, Rivale) restent celles du personnage.
    /// Modèle pur, testable ; GenealogyView le dessine.</summary>
    public static class Genealogy
    {
        public const int MaxDepth = 4;
        public const int MaxNodes = 120;

        private sealed class Pending { public BinderItem Item; public GenealogyNode Node; }

        public static List<GenealogyNode> Build(Project project, BinderItem self)
        {
            var nodes = new List<GenealogyNode>();
            if (self == null) return nodes;
            var byKey = new Dictionary<string, GenealogyNode>(StringComparer.Ordinal);
            var selfNode = new GenealogyNode
            {
                Key = self.Id ?? "", Label = self.Title ?? "", IsSelf = true, Lane = RelationLane.Direct, Lineal = true,
                Gender = project == null ? 'n' : RelationKinds.GenderOf(self, project.TemplateOf(self)), ImageId = self.ImageId
            };
            nodes.Add(selfNode);
            byKey[selfNode.Key] = selfNode;
            var queue = new Queue<Pending>();
            queue.Enqueue(new Pending { Item = self, Node = selfNode });
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                var source = current.Node;
                foreach (var relation in current.Item.Relations)
                {
                    var target = project == null || relation.TargetId == null ? null : project.FindById(relation.TargetId);
                    var label = target != null ? target.Title : relation.Name;
                    if (string.IsNullOrEmpty(label)) continue;
                    var key = target != null ? target.Id : "libre:" + relation.Id;
                    if (key == source.Key) continue;
                    var info = RelationKinds.Find(relation.Kind);
                    if (info == null)
                    {
                        // Une nature libre (Mentor, Rivale) : celles du personnage
                        // seulement, dans la bande « autres ».
                        if (!source.IsSelf || byKey.ContainsKey(key)) continue;
                        var free = new GenealogyNode
                        {
                            Key = key, Label = label, Kind = RelationKinds.Canonical(relation.Kind), TargetId = target != null ? target.Id : null,
                            Lane = RelationLane.Other, ViaKey = source.Key, Depth = 1, ImageId = target != null ? target.ImageId : null
                        };
                        nodes.Add(free);
                        byKey[key] = free;
                        continue;
                    }
                    GenealogyNode existing;
                    if (byKey.TryGetValue(key, out existing))
                    {
                        Link(source, existing, info);
                        continue;
                    }
                    // Par rebond (2.0.0) : tout ce qu'une fiche liée déclare entre
                    // dans l'arbre — ses partenaires, ses ex, ses cousins compris —,
                    // dans la limite de MaxDepth rebonds et de MaxNodes personnes.
                    if (!source.IsSelf && (source.Depth + 1 > MaxDepth || byKey.Count >= MaxNodes)) continue;
                    var lineal = source.IsSelf ? info.Lane == RelationLane.Direct
                        : source.Lineal && info.Lane == RelationLane.Direct
                            && ((source.Generation <= 0 && info.Generation < 0) || (source.Generation >= 0 && info.Generation > 0));
                    var gender = target != null && project != null ? RelationKinds.GenderOf(target, project.TemplateOf(target)) : 'n';
                    if (gender == 'n') gender = info.Gender;
                    var created = new GenealogyNode
                    {
                        Key = key, Label = label, TargetId = target != null ? target.Id : null,
                        Generation = source.Generation + info.Generation,
                        Kind = source.IsSelf ? RelationKinds.Canonical(relation.Kind) : "",
                        Family = info.Family,
                        // Le conjoint d'un autre n'est pas celui du personnage : collatéral.
                        Lane = source.IsSelf ? info.Lane : lineal ? RelationLane.Direct : RelationLane.Side,
                        Inferred = !source.IsSelf, ViaKey = source.Key, Depth = source.Depth + 1, Lineal = lineal,
                        Gender = gender, ImageId = target != null ? target.ImageId : null
                    };
                    Link(source, created, info);
                    nodes.Add(created);
                    byKey[key] = created;
                    if (target != null && created.Depth < MaxDepth && target.Relations.Count > 0)
                        queue.Enqueue(new Pending { Item = target, Node = created });
                }
            }
            foreach (var node in nodes)
                if (node.Inferred) node.Kind = InferredKind(node, byKey);
            FillGaps(nodes, selfNode);
            nodes.Sort(delegate(GenealogyNode a, GenealogyNode b)
            {
                if (a.IsSelf != b.IsSelf) return a.IsSelf ? -1 : 1;
                if (a.Generation != b.Generation) return a.Generation.CompareTo(b.Generation);
                if (a.Lane != b.Lane) return a.Lane.CompareTo(b.Lane);
                if (a.Inferred != b.Inferred) return a.Inferred ? 1 : -1;
                return string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase);
            });
            return nodes;
        }

        /// <summary>Ce qu'une relation source → cible apprend des liens de
        /// parenté : « Père » (la cible est parent de la source), « Fils » (la
        /// source est parent de la cible), la fratrie, les partenaires.</summary>
        private static void Link(GenealogyNode source, GenealogyNode target, RelationKindInfo info)
        {
            if (info.Generation == 0 && info.Lane != RelationLane.Other) Peer(source, target, info);
            if (info.Lane == RelationLane.Partner) { Partner(source, target); return; }
            switch (info.Family)
            {
                case "parent": AddOnce(source.ParentKeys, target.Key); break;
                case "child": AddOnce(target.ParentKeys, source.Key); break;
                case "sibling": AddOnce(source.SiblingKeys, target.Key); AddOnce(target.SiblingKeys, source.Key); break;
            }
        }

        private static void Partner(GenealogyNode a, GenealogyNode b)
        {
            AddOnce(a.PartnerKeys, b.Key);
            AddOnce(b.PartnerKeys, a.Key);
        }

        /// <summary>Note la famille d'un lien du même niveau, dans les deux sens.
        /// Deux relations pour la même paire (Amant, puis Ex) : « ex » l'emporte
        /// — c'est fini —, puis un lien de couple sur un lien de parenté ; à
        /// rang égal, la première déclarée (la plus proche du personnage).</summary>
        private static void Peer(GenealogyNode a, GenealogyNode b, RelationKindInfo info)
        {
            string known;
            if (a.PeerFamilies.TryGetValue(b.Key, out known) && PeerRank(known) >= PeerRank(info.Family)) return;
            a.PeerFamilies[b.Key] = info.Family;
            b.PeerFamilies[a.Key] = info.Family;
        }

        private static int PeerRank(string family)
        {
            if (family == "ex") return 2;
            return IsPartnerFamily(family) ? 1 : 0;
        }

        /// <summary>La famille est-elle un lien de couple (voie « partenaires » du schéma) ?</summary>
        public static bool IsPartnerFamily(string family)
        {
            foreach (var kind in RelationKinds.Schema.Kinds)
                if (kind.Family == family) return kind.Lane == RelationLane.Partner;
            return false;
        }

        private static void AddOnce(List<string> list, string key)
        {
            if (!list.Contains(key)) list.Add(key);
        }

        // ------------------------------------------------- les étapes manquantes

        /// <summary>Les étapes manquantes de la ligne directe (1.1.1, Rémi) :
        /// Raeza déclare Zenxix « Grand-père » sans qu'aucune fiche ne dise qui
        /// sont ses parents — une case « ??? » (nature « Parent ») prend la
        /// génération vide entre eux, et l'arbre garde sa forme. De même vers
        /// le bas (« Petite-fille » sans enfant connu : « ??? », « Enfant »).
        /// Une case par génération ENTIÈREMENT vide ; dès qu'une génération a
        /// quelqu'un en ligne directe, les présomptions d'EffectiveParents
        /// suffisent.</summary>
        private static void FillGaps(List<GenealogyNode> nodes, GenealogyNode self)
        {
            var min = 0; var max = 0;
            foreach (var node in nodes)
                if (OnLine(node)) { min = Math.Min(min, node.Generation); max = Math.Max(max, node.Generation); }
            // Vers le haut : de la génération la plus ancienne vers le personnage.
            for (var g = min + 1; g <= -1; g++)
            {
                if (LineAt(nodes, g).Count > 0) continue;
                var above = new List<GenealogyNode>();
                foreach (var candidate in LineAt(nodes, g - 1))
                {
                    var hasChild = false;
                    foreach (var node in nodes) if (node.ParentKeys.Contains(candidate.Key)) { hasChild = true; break; }
                    if (!hasChild) above.Add(candidate);
                }
                if (above.Count == 0) continue;
                var missing = Missing(g, self);
                foreach (var parent in above) missing.ParentKeys.Add(parent.Key);
                if (g == -1) AddOnce(self.ParentKeys, missing.Key);
                nodes.Add(missing);
            }
            // Vers le bas : de la génération la plus lointaine vers le personnage.
            for (var g = max - 1; g >= 1; g--)
            {
                if (LineAt(nodes, g).Count > 0) continue;
                var below = new List<GenealogyNode>();
                foreach (var candidate in LineAt(nodes, g + 1))
                {
                    var hasParent = false;
                    foreach (var key in candidate.ParentKeys)
                        foreach (var node in nodes) if (node.Key == key) { hasParent = true; break; }
                    if (!hasParent) below.Add(candidate);
                }
                if (below.Count == 0) continue;
                var missing = Missing(g, self);
                foreach (var child in below) AddOnce(child.ParentKeys, missing.Key);
                if (g == 1) missing.ParentKeys.Add(self.Key);
                nodes.Add(missing);
            }
        }

        private static bool OnLine(GenealogyNode node)
        {
            return !node.IsSelf && node.Lineal && node.Lane == RelationLane.Direct;
        }

        private static List<GenealogyNode> LineAt(List<GenealogyNode> nodes, int generation)
        {
            var list = new List<GenealogyNode>();
            foreach (var node in nodes) if (OnLine(node) && node.Generation == generation) list.Add(node);
            return list;
        }

        private static GenealogyNode Missing(int generation, GenealogyNode self)
        {
            return new GenealogyNode
            {
                Key = "vide:" + generation, Label = "???", Kind = LinealWord(generation, 'n'), Placeholder = true,
                Generation = generation, Lane = RelationLane.Direct, Lineal = true, ViaKey = self.Key,
                Family = generation == -1 ? "parent" : generation == 1 ? "child" : generation < 0 ? "grandparent" : "grandchild",
                Depth = Math.Abs(generation)
            };
        }

        /// <summary>La nature d'un nœud pour le code couleur (1.1.1).</summary>
        public static GenealogyNature NatureOf(GenealogyNode node)
        {
            if (node == null) return GenealogyNature.Other;
            if (node.IsSelf) return GenealogyNature.Self;
            if (node.Placeholder) return GenealogyNature.Missing;
            if (node.Lane == RelationLane.Other) return GenealogyNature.Other;
            if (node.Lane == RelationLane.Partner) return GenealogyNature.Partner;
            if (node.Lineal && node.Lane == RelationLane.Direct) return GenealogyNature.Direct;
            if (node.Generation == 0)
            {
                // La fratrie DU PERSONNAGE : sa nature dit « Frère », « Sœur » (déclarée,
                // ou déduite — l'enfant d'un parent) ; « Frère de Kael » est un allié.
                var info = RelationKinds.Find(node.Kind);
                if (info != null && info.Family == "sibling") return GenealogyNature.Sibling;
            }
            return GenealogyNature.Collateral;
        }

        // ------------------------------------------------------- les libellés

        /// <summary>La nature d'une personne trouvée par rebond, vue depuis le
        /// personnage : en ligne directe, le mot de sa génération (« Arrière-
        /// grand-mère ») ; la fratrie d'un ascendant, oncle ou grand-oncle ;
        /// l'enfant d'un ascendant, frère ou oncle ; l'enfant de la fratrie,
        /// neveu ; l'enfant d'un oncle, cousin ; sinon « Père d'Abel » — la
        /// nature déclarée et le nom de la fiche qui la déclare.</summary>
        private static string InferredKind(GenealogyNode node, Dictionary<string, GenealogyNode> byKey)
        {
            var g = node.Generation;
            var gender = node.Gender;
            if (node.Lineal && g != 0) return LinealWord(g, gender);
            GenealogyNode via;
            if (node.ViaKey == null || !byKey.TryGetValue(node.ViaKey, out via)) via = null;
            if (via != null)
            {
                var viaUncle = via.Family == "uncle" && via.Lane == RelationLane.Side;
                var viaSibling = via.Family == "sibling" && via.Generation == 0;
                if (node.Family == "sibling" && via.Lineal && via.Generation < 0) return UncleWord(g, gender);
                if (node.Family == "child" && via.Lineal && via.Generation < 0)
                {
                    if (g == 0) return RelationKinds.Gendered("sibling", gender);
                    if (g < 0) return UncleWord(g, gender);
                }
                if (node.Family == "child" && (viaSibling || (via.Family == "sibling" && via.Lineal)) && g == 1) return RelationKinds.Gendered("nephew", gender);
                if (node.Family == "child" && viaUncle && g == 0) return RelationKinds.Gendered("cousin", gender);
                if (node.Family == "sibling" && viaUncle) return RelationKinds.Gendered("uncle", gender);
                var word = node.Family.Length > 0 ? RelationKinds.Gendered(node.Family, gender) : "";
                if (word.Length > 0) return word + " " + Of(via.Label);
            }
            return node.Family.Length > 0 ? RelationKinds.Gendered(node.Family, gender) : "relation";
        }

        /// <summary>Le mot d'une génération en ligne directe : Père, Grand-mère,
        /// Arrière-grand-parent, Aïeul·e ; Fils, Petite-fille, Arrière-petit-
        /// enfant, Descendant·e.</summary>
        public static string LinealWord(int generation, char gender)
        {
            switch (generation)
            {
                case -1: return RelationKinds.Gendered("parent", gender);
                case -2: return RelationKinds.Gendered("grandparent", gender);
                case -3: return "Arrière-" + Lower(RelationKinds.Gendered("grandparent", gender));
                case 1: return RelationKinds.Gendered("child", gender);
                case 2: return RelationKinds.Gendered("grandchild", gender);
                case 3: return "Arrière-" + Lower(RelationKinds.Gendered("grandchild", gender));
            }
            if (generation < 0) return gender == 'f' ? "Aïeule" : "Aïeul";
            return gender == 'f' ? "Descendante" : "Descendant";
        }

        /// <summary>Oncle ou tante (-1), grand-oncle (-2), arrière-grand-oncle (-3).</summary>
        public static string UncleWord(int generation, char gender)
        {
            var word = RelationKinds.Gendered("uncle", gender);
            if (generation >= -1) return word;
            if (generation == -2) return "Grand-" + Lower(word);
            return "Arrière-grand-" + Lower(word);
        }

        private static string Lower(string word)
        {
            return word.Length == 0 ? word : char.ToLowerInvariant(word[0]) + word.Substring(1);
        }

        /// <summary>« de Marc », « d'Abel » (élision devant une voyelle ou un h).</summary>
        public static string Of(string name)
        {
            var trimmed = (name ?? "").Trim();
            if (trimmed.Length == 0) return "";
            var first = char.ToLowerInvariant(trimmed[0]);
            var folded = first.ToString().Normalize(System.Text.NormalizationForm.FormD)[0];
            return ("aeiouyh".IndexOf(folded) >= 0 ? "d'" : "de ") + trimmed;
        }

        // ------------------------------------------------------ les générations

        /// <summary>Les générations présentes, de la plus ancienne à la plus
        /// récente — la génération 0 toujours incluse.</summary>
        public static List<int> Generations(List<GenealogyNode> nodes)
        {
            var set = new SortedDictionary<int, bool>();
            set[0] = true;
            foreach (var node in nodes)
                if (node.Lane != RelationLane.Other) set[node.Generation] = true;
            return new List<int>(set.Keys);
        }

        // ------------------------------------------------------- la mise en rangées

        /// <summary>Les parents EFFECTIFS de chaque nœud placé : ceux qu'il
        /// déclare ou qui le déclarent ; à défaut ceux de sa fratrie ; à défaut
        /// la présomption d'avant la 1.1.1 — un enfant du personnage sans autre
        /// parent connu pend du personnage et de ses partenaires, un parent sans
        /// parents connus pend du groupe des grands-parents, un oncle de même,
        /// un cousin des oncles, un neveu de la fratrie.</summary>
        public static Dictionary<string, List<string>> EffectiveParents(List<GenealogyNode> nodes)
        {
            var byKey = new Dictionary<string, GenealogyNode>(StringComparer.Ordinal);
            foreach (var node in nodes) if (node.Lane != RelationLane.Other || node.IsSelf) byKey[node.Key] = node;
            var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var node in byKey.Values)
            {
                var parents = new List<string>();
                foreach (var key in node.ParentKeys) if (byKey.ContainsKey(key) && key != node.Key) AddOnce(parents, key);
                result[node.Key] = parents;
            }
            // La fratrie partage ses parents (tant que ça apprend quelque chose).
            for (var pass = 0; pass < 6; pass++)
            {
                var changed = false;
                foreach (var node in byKey.Values)
                {
                    if (result[node.Key].Count > 0) continue;
                    foreach (var siblingKey in node.SiblingKeys)
                    {
                        List<string> theirs;
                        if (!result.TryGetValue(siblingKey, out theirs) || theirs.Count == 0) continue;
                        result[node.Key] = new List<string>(theirs);
                        changed = true;
                        break;
                    }
                }
                if (!changed) break;
            }
            // Un seul parent connu : son partenaire est présumé co-parent — s'il
            // n'en a QU'UN, et que ce n'est pas un ex (2.0.0 : un enfant ne pend
            // plus d'office de tous les partenaires du personnage).
            foreach (var node in byKey.Values)
            {
                var mine = result[node.Key];
                if (mine.Count != 1) continue;
                GenealogyNode parent;
                if (!byKey.TryGetValue(mine[0], out parent)) continue;
                var mate = CoParent(parent, byKey);
                if (mate != null && mate != node.Key) AddOnce(mine, mate);
            }
            // Les présomptions, pour ce que les fiches ne disent pas — et
            // seulement quand il n'y a qu'UNE lecture possible (2.0.0, 21/12,
            // Rémi) : le grand-père maternel connu ne devient plus d'office le
            // père du père ; un grand-parent déclaré sans dire de quel côté ne
            // se rattache à un parent que si le personnage n'en a qu'un. Ce que
            // l'arbre ne sait pas rattacher pend en tirets (GenealogyView).
            GenealogyNode self = null;
            foreach (var node in byKey.Values) if (node.IsSelf) self = node;
            // D'abord la ligne directe, puis les collatéraux (qui en dépendent).
            foreach (var node in byKey.Values)
            {
                if (result[node.Key].Count > 0 || (node.Lane != RelationLane.Direct && !node.IsSelf)) continue;
                List<string> presumed = null;
                if (node.IsSelf) presumed = Keys(byKey.Values, delegate(GenealogyNode n) { return !n.IsSelf && n.Lane == RelationLane.Direct && n.Generation == -1; });
                else if (node.Inferred) presumed = null; // trouvé par rebond sans parents connus : pend de la fiche qui le déclare
                else if (node.Generation <= -1)
                {
                    // Seul de sa génération en ligne directe : les ascendants du
                    // dessus dont personne n'est déjà l'enfant sont les siens —
                    // un couple au plus.
                    var alone = Keys(byKey.Values, delegate(GenealogyNode n) { return !n.IsSelf && n.Lane == RelationLane.Direct && n.Generation == node.Generation; });
                    if (alone.Count == 1)
                    {
                        var above = node.Generation - 1;
                        var claimed = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var list in result.Values) foreach (var key in list) claimed.Add(key);
                        var free = Keys(byKey.Values, delegate(GenealogyNode n) { return !n.IsSelf && n.Lane == RelationLane.Direct && n.Generation == above && !claimed.Contains(n.Key); });
                        if (OneFamily(free, byKey)) presumed = free;
                    }
                }
                else if (node.Generation == 1 && self != null)
                {
                    presumed = new List<string> { self.Key };
                    var mate = CoParent(self, byKey);
                    if (mate != null) AddOnce(presumed, mate);
                }
                else if (node.Generation >= 2)
                {
                    // Un petit-enfant sans parent connu : l'enfant du personnage, s'il n'en a qu'un.
                    var above = node.Generation - 1;
                    var only = Keys(byKey.Values, delegate(GenealogyNode n) { return !n.IsSelf && n.Lane == RelationLane.Direct && n.Generation == above; });
                    if (only.Count == 1) presumed = only;
                }
                if (presumed != null && presumed.Count > 0) result[node.Key] = presumed;
            }
            foreach (var node in byKey.Values)
            {
                if (result[node.Key].Count > 0 || node.Lane == RelationLane.Direct || node.IsSelf || node.Inferred) continue;
                List<string> presumed = null;
                if (node.Family == "sibling" && node.Generation == 0 && self != null) presumed = new List<string>(result[self.Key]);
                else if (node.Family == "uncle")
                {
                    // L'oncle est le frère d'un parent : il partage ses parents — si le personnage n'a qu'un parent de cette génération.
                    var only = Keys(byKey.Values, delegate(GenealogyNode n) { return !n.IsSelf && n.Lane == RelationLane.Direct && n.Generation == node.Generation; });
                    if (only.Count == 1) presumed = new List<string>(result[only[0]]);
                }
                else if (node.Family == "cousin")
                {
                    var uncles = Keys(byKey.Values, delegate(GenealogyNode n) { return n.Family == "uncle" && n.Lane == RelationLane.Side && n.Generation == node.Generation - 1; });
                    if (OneFamily(uncles, byKey)) presumed = uncles;
                }
                else if (node.Family == "nephew")
                {
                    var siblings = Keys(byKey.Values, delegate(GenealogyNode n) { return n.Family == "sibling" && n.Generation == node.Generation - 1; });
                    if (siblings.Count == 1) presumed = siblings;
                }
                if (presumed != null && presumed.Count > 0) result[node.Key] = presumed;
            }
            return result;
        }

        /// <summary>Le co-parent présumé d'un parent seul : son unique partenaire
        /// présent dans l'arbre, hors ex ; null s'il n'en a pas ou en a plusieurs.</summary>
        private static string CoParent(GenealogyNode parent, Dictionary<string, GenealogyNode> byKey)
        {
            string found = null;
            foreach (var key in parent.PartnerKeys)
            {
                if (!byKey.ContainsKey(key)) continue;
                string family;
                if (parent.PeerFamilies.TryGetValue(key, out family) && family == "ex") continue;
                if (found != null) return null;
                found = key;
            }
            return found;
        }

        /// <summary>Une seule famille possible : une personne, ou un couple (deux
        /// personnes que rien ne dit séparées — partenaires déclarés ou non).</summary>
        private static bool OneFamily(List<string> keys, Dictionary<string, GenealogyNode> byKey)
        {
            if (keys.Count == 1) return true;
            if (keys.Count != 2) return false;
            GenealogyNode a;
            string family;
            if (byKey.TryGetValue(keys[0], out a) && a.PeerFamilies.TryGetValue(keys[1], out family)) return IsPartnerFamily(family);
            return true;
        }

        private static List<string> Keys(IEnumerable<GenealogyNode> nodes, Func<GenealogyNode, bool> test)
        {
            var keys = new List<string>();
            foreach (var node in nodes) if (test(node)) keys.Add(node.Key);
            return keys;
        }

        /// <summary>Les rangées, une par génération présente, chacune dans
        /// l'ordre de dessin : les enfants d'un même couple se suivent, sous
        /// leurs parents, dans l'ordre des couples de la rangée du dessus ; un
        /// partenaire se colle à son partenaire (à gauche pour le premier, à
        /// droite pour les suivants — Mathieu, Suzanne, Albert) ; le reste
        /// (partenaires, le personnage, la ligne directe, les collatéraux) en
        /// fin de rangée.</summary>
        public static List<GenealogyRow> Rows(List<GenealogyNode> nodes)
        {
            var parents = EffectiveParents(nodes);
            var byKey = new Dictionary<string, GenealogyNode>(StringComparer.Ordinal);
            foreach (var node in nodes) if (parents.ContainsKey(node.Key)) byKey[node.Key] = node;
            var partners = PartnerMap(byKey, parents);
            var rows = new List<GenealogyRow>();
            foreach (var generation in Generations(nodes))
            {
                var row = new GenealogyRow { Generation = generation };
                var members = new List<GenealogyNode>();
                foreach (var node in byKey.Values) if (node.Generation == generation) members.Add(node);
                var previous = rows.Count > 0 ? rows[rows.Count - 1] : null;
                var seed = new List<GenealogyNode>();
                if (previous != null && previous.Generation == generation - 1)
                    foreach (var couple in CouplesBetween(previous, members, parents, byKey))
                        foreach (var child in couple.Children) if (!seed.Contains(child)) seed.Add(child);
                var rest = new List<GenealogyNode>();
                foreach (var node in members) if (!seed.Contains(node)) rest.Add(node);
                rest.Sort(delegate(GenealogyNode a, GenealogyNode b)
                {
                    var ra = Rank(a); var rb = Rank(b);
                    if (ra != rb) return ra.CompareTo(rb);
                    return string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase);
                });
                var order = new List<GenealogyNode>(seed);
                order.AddRange(rest);
                var placed = new HashSet<string>(StringComparer.Ordinal);
                foreach (var node in order)
                {
                    if (placed.Contains(node.Key)) continue;
                    var mates = new List<GenealogyNode>();
                    var posed = new List<GenealogyNode>();
                    List<string> mateKeys;
                    if (partners.TryGetValue(node.Key, out mateKeys))
                        foreach (var key in mateKeys)
                        {
                            GenealogyNode mate;
                            if (!byKey.TryGetValue(key, out mate) || mate.Generation != generation) continue;
                            if (placed.Contains(key)) posed.Add(mate); else mates.Add(mate);
                        }
                    if (mates.Count == 0 && posed.Count > 0)
                    {
                        // Tous ses partenaires sont déjà posés : il se colle au
                        // premier (après lui, derrière ses autres partenaires).
                        var at = row.Nodes.IndexOf(posed[0]) + 1;
                        while (at < row.Nodes.Count && partners[posed[0].Key].Contains(row.Nodes[at].Key)) at++;
                        row.Nodes.Insert(at, node);
                        placed.Add(node.Key);
                        continue;
                    }
                    if (mates.Count >= 2) { row.Nodes.Add(mates[0]); placed.Add(mates[0].Key); }
                    row.Nodes.Add(node); placed.Add(node.Key);
                    for (var i = mates.Count >= 2 ? 1 : 0; i < mates.Count; i++) { row.Nodes.Add(mates[i]); placed.Add(mates[i].Key); }
                }
                rows.Add(row);
            }
            return rows;
        }

        private static int Rank(GenealogyNode node)
        {
            if (node.Lane == RelationLane.Partner) return 0;
            if (node.IsSelf) return 1;
            if (node.Lane == RelationLane.Direct) return 2;
            return 3;
        }

        /// <summary>Les partenaires pour l'ordre : ceux déclarés, et ceux qui
        /// ont un enfant en commun (co-parents).</summary>
        private static Dictionary<string, List<string>> PartnerMap(Dictionary<string, GenealogyNode> byKey, Dictionary<string, List<string>> parents)
        {
            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var node in byKey.Values)
            {
                var mates = new List<string>();
                foreach (var key in node.PartnerKeys) if (byKey.ContainsKey(key)) AddOnce(mates, key);
                map[node.Key] = mates;
            }
            foreach (var pair in parents)
                for (var i = 0; i < pair.Value.Count; i++)
                    for (var j = 0; j < pair.Value.Count; j++)
                        if (i != j && map.ContainsKey(pair.Value[i])) AddOnce(map[pair.Value[i]], pair.Value[j]);
            return map;
        }

        /// <summary>Les couples entre une rangée de parents et les nœuds de la
        /// génération suivante : les enfants groupés par leurs parents effectifs
        /// présents dans la rangée du dessus, dans l'ordre de ces parents (le
        /// plus à gauche d'abord) ; les enfants de chaque couple triés par nom.</summary>
        private static List<GenealogyCouple> CouplesBetween(GenealogyRow parentsRow, List<GenealogyNode> children, Dictionary<string, List<string>> parents, Dictionary<string, GenealogyNode> byKey)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < parentsRow.Nodes.Count; i++) index[parentsRow.Nodes[i].Key] = i;
            var groups = new Dictionary<string, GenealogyCouple>(StringComparer.Ordinal);
            var ordered = new List<GenealogyCouple>();
            foreach (var child in children)
            {
                var mine = new List<string>();
                List<string> declared;
                if (parents.TryGetValue(child.Key, out declared))
                    foreach (var key in declared) if (index.ContainsKey(key)) mine.Add(key);
                if (mine.Count == 0) continue;
                mine.Sort(delegate(string a, string b) { return index[a].CompareTo(index[b]); });
                var signature = string.Join("\u0001", mine.ToArray());
                GenealogyCouple couple;
                if (!groups.TryGetValue(signature, out couple))
                {
                    couple = new GenealogyCouple();
                    foreach (var key in mine) { couple.Parents.Add(byKey[key]); if (byKey[key].IsSelf) couple.WithSelf = true; }
                    groups[signature] = couple;
                    ordered.Add(couple);
                }
                couple.Children.Add(child);
            }
            foreach (var couple in ordered)
                couple.Children.Sort(delegate(GenealogyNode a, GenealogyNode b)
                {
                    if (a.IsSelf != b.IsSelf) return a.IsSelf ? -1 : 1;
                    return string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase);
                });
            ordered.Sort(delegate(GenealogyCouple a, GenealogyCouple b)
            {
                var ia = index[a.Parents[0].Key]; var ib = index[b.Parents[0].Key];
                if (ia != ib) return ia.CompareTo(ib);
                return index[a.Parents[a.Parents.Count - 1].Key].CompareTo(index[b.Parents[b.Parents.Count - 1].Key]);
            });
            return ordered;
        }

        /// <summary>Tous les couples de l'arbre, rangée par rangée (parents dans
        /// une rangée, enfants dans la suivante — génération + 1 strictement).
        /// Les enfants y sont dans l'ordre de leur rangée.</summary>
        public static List<GenealogyCouple> Couples(List<GenealogyNode> nodes, List<GenealogyRow> rows)
        {
            var parents = EffectiveParents(nodes);
            var byKey = new Dictionary<string, GenealogyNode>(StringComparer.Ordinal);
            foreach (var node in nodes) if (parents.ContainsKey(node.Key)) byKey[node.Key] = node;
            var result = new List<GenealogyCouple>();
            for (var r = 0; r + 1 < rows.Count; r++)
            {
                if (rows[r + 1].Generation != rows[r].Generation + 1) continue;
                result.AddRange(CouplesBetween(rows[r], rows[r + 1].Nodes, parents, byKey));
            }
            return result;
        }

        /// <summary>Les paires de partenaires déclarés d'une rangée (pour le
        /// trait d'union sans enfant) : chaque paire une fois.</summary>
        public static List<KeyValuePair<GenealogyNode, GenealogyNode>> PartnerPairs(List<GenealogyNode> nodes)
        {
            var byKey = new Dictionary<string, GenealogyNode>(StringComparer.Ordinal);
            foreach (var node in nodes) if (node.Lane != RelationLane.Other || node.IsSelf) byKey[node.Key] = node;
            var pairs = new List<KeyValuePair<GenealogyNode, GenealogyNode>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in byKey.Values)
                foreach (var key in node.PartnerKeys)
                {
                    GenealogyNode mate;
                    if (!byKey.TryGetValue(key, out mate) || mate.Generation != node.Generation) continue;
                    var signature = string.CompareOrdinal(node.Key, key) < 0 ? node.Key + "\u0001" + key : key + "\u0001" + node.Key;
                    if (seen.Add(signature)) pairs.Add(new KeyValuePair<GenealogyNode, GenealogyNode>(node, mate));
                }
            return pairs;
        }

        /// <summary>Les liens du même niveau (2.0.0), chaque paire une fois, dans
        /// l'ordre de l'arbre : couples (époux, amoureux, amants, ex), fratries,
        /// cousins… — la vue leur donne une couleur par famille.</summary>
        public static List<GenealogyBond> Bonds(List<GenealogyNode> nodes)
        {
            var byKey = new Dictionary<string, GenealogyNode>(StringComparer.Ordinal);
            foreach (var node in nodes) if (node.Lane != RelationLane.Other || node.IsSelf) byKey[node.Key] = node;
            var bonds = new List<GenealogyBond>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in nodes)
            {
                if (!byKey.ContainsKey(node.Key)) continue;
                foreach (var pair in node.PeerFamilies)
                {
                    GenealogyNode mate;
                    if (!byKey.TryGetValue(pair.Key, out mate) || mate.Generation != node.Generation) continue;
                    var signature = string.CompareOrdinal(node.Key, pair.Key) < 0 ? node.Key + "\u0001" + pair.Key : pair.Key + "\u0001" + node.Key;
                    if (seen.Add(signature)) bonds.Add(new GenealogyBond { A = node, B = mate, Family = pair.Value, Partner = IsPartnerFamily(pair.Value) });
                }
            }
            return bonds;
        }
    }
}
