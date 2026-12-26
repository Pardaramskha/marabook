using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.Persistence
{
    /// <summary>IMPORTER DEPUIS UN .PLOT (2.0.0, 04/12/2026, Rémi) : prendre dans un AUTRE projet des
    /// éléments de la Pile (écrits, recherche, fiches, plans, frises, cartes mentales, cartes) et du
    /// cadre (styles, modèles et catégories de fiches, calendriers et mondes, dictionnaire, polices
    /// incorporées), tout ou au détail.
    ///
    /// Le projet source est relu du disque POUR l'import, puis jeté : ses objets sont donc DÉPLACÉS
    /// dans le projet ouvert, jamais copiés. Ce dont un élément a besoin le suit sans qu'on le
    /// demande (ses styles, son modèle de fiche, sa catégorie, son calendrier, son monde, ses
    /// images) : c'est lu dans l'élément lui-même, tout identifiant qu'il cite est cherché dans le
    /// cadre du projet source.
    ///
    /// LES CONFLITS, dits avant d'importer (Preview) :
    /// — un élément dont l'identifiant existe déjà ici (deux projets nés du même fichier) arrive
    ///   en double, sous un nouvel identifiant ;
    /// — un style, un modèle, une catégorie du même identifiant, ou à défaut du même nom : celui
    ///   de CE projet est gardé, l'élément importé s'y rattache (un modèle du même nom dont les
    ///   champs ne correspondent pas arrive à part, « (importé) ») ;
    /// — un titre déjà pris : les liens [[titre]] mènent au premier trouvé ;
    /// — un mot du dictionnaire, une police incorporée déjà là : ceux de ce projet sont gardés.
    ///
    /// Tout l'import est UNE action annulable (Outcome.Revert / Reapply).</summary>
    public sealed class PlotImport
    {
        public const string FrameStyles = "styles", FrameSheets = "sheets", FrameTime = "time", FrameLexicon = "lexicon", FrameFonts = "fonts";
        public static readonly string[] Frames = { FrameStyles, FrameSheets, FrameTime, FrameLexicon, FrameFonts };

        /// <summary>Les racines de la Pile dont on importe le contenu (ni l'Accueil, ni la Corbeille ;
        /// l'Astrolabe et le Dictionnaire passent par le cadre).</summary>
        public static readonly string[] RootKeys =
        {
            Project.KeyWritings, Project.KeyResearch, Project.KeySheets, Project.KeyPlans,
            Project.KeyTimelines, Project.KeyMindMaps, Project.KeyMaps
        };

        public sealed class Row
        {
            public BinderItem Item;
            public int Depth;
        }

        public sealed class Note
        {
            public string Text;
            public bool Warning;
        }

        public readonly Project Source, Target;
        /// <summary>Les éléments cochés (un élément coché emporte ce qu'il contient).</summary>
        public readonly HashSet<string> Checked = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> CheckedFrames = new HashSet<string>(StringComparer.Ordinal);

        private readonly Dictionary<string, HashSet<string>> _refs = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private HashSet<string> _targetIds, _sourceIds;
        private Dictionary<string, List<string>> _targetTitles;

        public PlotImport(Project source, Project target)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (target == null) throw new ArgumentNullException("target");
            Source = source;
            Target = target;
        }

        // ================================================================ ce qui s'offre

        /// <summary>Les racines du projet source qui ont quelque chose à donner, dans l'ordre de la Pile.</summary>
        public List<BinderItem> Sections()
        {
            var sections = new List<BinderItem>();
            foreach (var root in Source.Roots)
                if (Array.IndexOf(RootKeys, root.CategoryKey) >= 0 && Rows(root).Count > 0) sections.Add(root);
            return sections;
        }

        /// <summary>Les éléments d'une racine, à plat, avec leur profondeur. Un gabarit de pages ne se
        /// prend pas seul : il vient avec son livre.</summary>
        public List<Row> Rows(BinderItem root)
        {
            var rows = new List<Row>();
            foreach (var child in root.Children) AddRows(child, 0, rows);
            return rows;
        }

        private static void AddRows(BinderItem item, int depth, List<Row> rows)
        {
            if (item.Kind == ItemKind.PageTemplate) return;
            rows.Add(new Row { Item = item, Depth = depth });
            foreach (var child in item.Children) AddRows(child, depth + 1, rows);
        }

        public static string KindLabel(BinderItem item)
        {
            switch (item.Kind)
            {
                case ItemKind.Folder: return "Dossier";
                case ItemKind.Text: return "Écrit";
                case ItemKind.Sheet: return "Fiche";
                case ItemKind.Media: return "Document";
                case ItemKind.Book: return "Livre";
                case ItemKind.PageTemplate: return "Gabarit";
                case ItemKind.Plan: return "Plan";
                case ItemKind.MindMap: return "Carte mentale";
                case ItemKind.Timeline: return "Frise";
                case ItemKind.Map: return "Carte";
                default: return "Élément";
            }
        }

        /// <summary>Un élément est-il pris, coché lui-même ou par l'un de ses parents ?</summary>
        public bool IsTaken(BinderItem item)
        {
            for (var node = item; node != null; node = node.Parent)
                if (Checked.Contains(node.Id)) return true;
            return false;
        }

        /// <summary>Pris par un parent (sa case ne se décoche pas seule) ?</summary>
        public bool IsInherited(BinderItem item)
        {
            return item.Parent != null && IsTaken(item.Parent);
        }

        public void SelectAll()
        {
            Checked.Clear();
            CheckedFrames.Clear();
            foreach (var root in Sections())
                foreach (var child in root.Children)
                    if (child.Kind != ItemKind.PageTemplate) Checked.Add(child.Id);
            foreach (var frame in Frames)
                if (FrameCount(frame) > 0) CheckedFrames.Add(frame);
        }

        public void SelectNone()
        {
            Checked.Clear();
            CheckedFrames.Clear();
        }

        public static string FrameTitle(string frame)
        {
            switch (frame)
            {
                case FrameStyles: return "Styles";
                case FrameSheets: return "Modèles et catégories de fiches";
                case FrameTime: return "Calendriers et mondes";
                case FrameLexicon: return "Dictionnaire du projet";
                case FrameFonts: return "Polices incorporées";
                default: return frame;
            }
        }

        /// <summary>Ce qu'un pan du cadre apporterait de NEUF à ce projet (0 = rien à prendre).</summary>
        public int FrameCount(string frame)
        {
            var plan = new Plan();
            var none = new HashSet<string>(StringComparer.Ordinal);
            switch (frame)
            {
                case FrameStyles: PlanStyles(plan, none, none, true); return plan.Styles.Count;
                case FrameSheets: PlanSheets(plan, none, true); return plan.Templates.Count + plan.Categories.Count;
                case FrameTime: PlanTime(plan, none, true); return plan.Systems.Count + plan.Worlds.Count;
                case FrameLexicon: PlanLexicon(plan); return plan.Words.Count;
                case FrameFonts: PlanFonts(plan); return plan.FontFamilies.Count;
                default: return 0;
            }
        }

        public string FrameDetail(string frame)
        {
            var count = FrameCount(frame);
            switch (frame)
            {
                case FrameStyles: return count == 0 ? "tous sont déjà dans ce projet" : TimeSystem.Count(count, "style que ce projet n'a pas", "styles que ce projet n'a pas");
                case FrameSheets: return count == 0 ? "tous sont déjà dans ce projet" : TimeSystem.Count(count, "modèle ou catégorie que ce projet n'a pas", "modèles et catégories que ce projet n'a pas");
                case FrameTime: return count == 0 ? (Source.TimeSystems.Count + Source.Worlds.Count == 0 ? "aucun" : "tous sont déjà dans ce projet") : TimeSystem.Count(count, "calendrier ou monde", "calendriers et mondes");
                case FrameLexicon: return count == 0 ? (Source.Lexicon.Count == 0 ? "aucun mot" : "tous ses mots sont déjà dans ce projet") : TimeSystem.Count(count, "mot que ce projet n'a pas", "mots que ce projet n'a pas");
                case FrameFonts:
                    return Source.FontFaces.Count == 0 ? "ce projet n'en incorpore pas"
                        : count == 0 ? "toutes sont déjà incorporées dans ce projet"
                        : TimeSystem.Count(count, "police", "polices") + ", " + Maps.SizeLabel(FontBytes(FontFamiliesToTake()));
                default: return "";
            }
        }

        // ================================================================ le plan (rien n'est touché)

        private sealed class Plan
        {
            public readonly List<BinderItem> Tops = new List<BinderItem>(), All = new List<BinderItem>();
            public readonly Dictionary<string, string> Map = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly List<BinderItem> Doubles = new List<BinderItem>();
            public readonly List<string> TitleClashes = new List<string>();
            public readonly List<string> MissingRoots = new List<string>();
            public readonly List<ParagraphStyle> Styles = new List<ParagraphStyle>();
            public readonly List<string> StyleKept = new List<string>(), StyleFreed = new List<string>();
            public readonly List<SheetTemplate> Templates = new List<SheetTemplate>();
            public readonly List<string> TemplateRenamed = new List<string>(), TemplateKept = new List<string>();
            public readonly List<SheetCategory> Categories = new List<SheetCategory>();
            public readonly List<TimeSystem> Systems = new List<TimeSystem>();
            public readonly List<World> Worlds = new List<World>();
            public readonly List<LexiconEntry> Words = new List<LexiconEntry>();
            public int WordsKept;
            public readonly List<string> Images = new List<string>();
            public readonly List<string> FontFamilies = new List<string>(), FontKept = new List<string>();
            public int Dangling;
        }

        private Plan Compute()
        {
            var plan = new Plan();
            if (_targetIds == null)
            {
                _targetIds = new HashSet<string>(StringComparer.Ordinal);
                _targetTitles = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var item in Target.AllItems())
                {
                    if (item.Id != null) _targetIds.Add(item.Id);
                    if (item.IsCategory || string.IsNullOrEmpty(item.Title)) continue;
                    var key = item.Kind + "|" + Fold(item.Title);
                    if (!_targetTitles.ContainsKey(key)) _targetTitles[key] = new List<string>();
                }
                _sourceIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in Source.AllItems()) if (item.Id != null && !item.IsCategory) _sourceIds.Add(item.Id);
            }
            foreach (var root in Source.Roots)
            {
                if (Array.IndexOf(RootKeys, root.CategoryKey) < 0) continue;
                var before = plan.All.Count;
                foreach (var child in root.Children) Take(child, false, plan);
                if (plan.All.Count > before && Target.Category(root.CategoryKey) == null) plan.MissingRoots.Add(root.Title);
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var refs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in plan.All)
            {
                ids.Add(item.Id);
                foreach (var value in RefsOf(item)) refs.Add(value);
            }
            foreach (var item in plan.All)
            {
                if (_targetIds.Contains(item.Id))
                {
                    plan.Map[item.Id] = Guid.NewGuid().ToString("N");
                    plan.Doubles.Add(item);
                }
                else if (!string.IsNullOrEmpty(item.Title) && item.Kind != ItemKind.PageTemplate && _targetTitles.ContainsKey(item.Kind + "|" + Fold(item.Title)))
                    plan.TitleClashes.Add(item.Title);
            }
            foreach (var value in refs)
                if (_sourceIds.Contains(value) && !ids.Contains(value) && !_targetIds.Contains(value)) plan.Dangling++;

            PlanStyles(plan, refs, ids, CheckedFrames.Contains(FrameStyles));
            PlanSheets(plan, refs, CheckedFrames.Contains(FrameSheets));
            PlanTime(plan, refs, CheckedFrames.Contains(FrameTime));
            if (CheckedFrames.Contains(FrameLexicon)) PlanLexicon(plan);
            if (CheckedFrames.Contains(FrameFonts)) PlanFonts(plan);
            foreach (var pair in Source.Images)
            {
                if (pair.Value == null || pair.Value.Length == 0 || !refs.Contains(pair.Key)) continue;
                ProjectImage mine;
                if (Target.Images.TryGetValue(pair.Key, out mine))
                {
                    // Le même identifiant : la même image (deux projets nés du même fichier), ou un hasard.
                    if (mine != null && mine.Length > 0 && mine.Length == pair.Value.Length) continue;
                    plan.Map[pair.Key] = Guid.NewGuid().ToString("N");
                }
                plan.Images.Add(pair.Key);
            }
            return plan;
        }

        private void Take(BinderItem item, bool inherited, Plan plan)
        {
            if (item.Kind == ItemKind.PageTemplate && !inherited) return;
            var on = inherited || Checked.Contains(item.Id);
            if (on)
            {
                if (!inherited) plan.Tops.Add(item);
                plan.All.Add(item);
            }
            foreach (var child in item.Children) Take(child, on, plan);
        }

        private void PlanStyles(Plan plan, HashSet<string> refs, HashSet<string> ids, bool whole)
        {
            foreach (var style in Source.Styles.Styles)
            {
                var owned = !style.IsGlobal && style.OwnerId != null && ids.Contains(style.OwnerId);
                var cited = refs.Contains(style.Id);
                if (!cited && !owned && !(whole && style.IsGlobal)) continue;
                // StyleSheet.Find se rabat sur « Corps » : ici, le style de cet identifiant ou rien.
                ParagraphStyle mine = null;
                foreach (var candidate in Target.Styles.Styles) if (candidate.Id == style.Id) { mine = candidate; break; }
                if (mine == null && !owned)
                    foreach (var candidate in Target.Styles.Styles)
                        if (candidate.IsGlobal && candidate.IsSeparator == style.IsSeparator && Fold(candidate.Name) == Fold(style.Name)) { mine = candidate; break; }
                if (mine == null)
                {
                    plan.Styles.Add(style);
                    if (!style.IsGlobal && !owned) plan.StyleFreed.Add(style.Name);
                    continue;
                }
                if (mine.Id != style.Id) plan.Map[style.Id] = mine.Id;
                if (cited && !FlatSame(style, mine)) plan.StyleKept.Add(mine.Name);
            }
        }

        private void PlanSheets(Plan plan, HashSet<string> refs, bool whole)
        {
            // Les catégories d'abord : une catégorie ajoutée demande son modèle et sa catégorie d'ensemble.
            var wanted = new List<SheetCategory>();
            foreach (var category in Source.SheetCategories)
                if (whole || refs.Contains(category.Id)) wanted.Add(category);
            for (var i = 0; i < wanted.Count; i++)
            {
                var parent = wanted[i].ParentId == null ? null : Source.FindSheetCategory(wanted[i].ParentId);
                if (parent != null && !wanted.Contains(parent)) wanted.Add(parent);
            }
            var templates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var category in wanted)
            {
                var mine = Target.FindSheetCategory(category.Id);
                if (mine == null)
                    foreach (var candidate in Target.SheetCategories)
                        if (Fold(candidate.Name) == Fold(category.Name)) { mine = candidate; break; }
                if (mine == null)
                {
                    plan.Categories.Add(category);
                    if (category.TemplateId != null) templates.Add(category.TemplateId);
                }
                else if (mine.Id != category.Id) plan.Map[category.Id] = mine.Id;
            }
            foreach (var template in Source.Templates)
            {
                if (!whole && !refs.Contains(template.Id) && !templates.Contains(template.Id)) continue;
                var mine = Target.FindTemplate(template.Id);
                if (mine != null)
                {
                    if (refs.Contains(template.Id) && !Matches(template, mine, null)) plan.TemplateKept.Add(mine.Name);
                    continue;
                }
                foreach (var candidate in Target.Templates)
                    if (Fold(candidate.Name) == Fold(template.Name)) { mine = candidate; break; }
                if (mine != null && Matches(template, mine, plan.Map)) { plan.Map[template.Id] = mine.Id; continue; }
                plan.Templates.Add(template);
                if (mine != null) plan.TemplateRenamed.Add(template.Name);
            }
        }

        /// <summary>Le modèle d'ici sait-il porter les fiches de celui-là ? Chaque champ, chaque axe du
        /// radar y a son pareil (même nom, même nature) ; map reçoit alors les identifiants à traduire.</summary>
        private static bool Matches(SheetTemplate theirs, SheetTemplate mine, Dictionary<string, string> map)
        {
            var found = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in theirs.Fields)
            {
                SheetField twin = null;
                foreach (var candidate in mine.Fields)
                    if (candidate.Id == field.Id || (Fold(candidate.Name) == Fold(field.Name) && candidate.Kind == field.Kind)) { twin = candidate; break; }
                if (twin == null) return false;
                if (twin.Id != field.Id) found[field.Id] = twin.Id;
            }
            foreach (var axis in theirs.RadarAxes)
            {
                RadarAxis twin = null;
                foreach (var candidate in mine.RadarAxes)
                    if (candidate.Id == axis.Id || Fold(candidate.Name) == Fold(axis.Name)) { twin = candidate; break; }
                if (twin == null) return false;
                if (twin.Id != axis.Id) found[axis.Id] = twin.Id;
            }
            if (map != null) foreach (var pair in found) map[pair.Key] = pair.Value;
            return true;
        }

        private void PlanTime(Plan plan, HashSet<string> refs, bool whole)
        {
            var systems = new List<TimeSystem>();
            var worlds = new List<World>();
            foreach (var system in Source.TimeSystems) if (whole || refs.Contains(system.Id)) systems.Add(system);
            foreach (var world in Source.Worlds) if (whole || refs.Contains(world.Id)) worlds.Add(world);
            // Un calendrier vit dans un monde, un monde se règle sur un calendrier : jusqu'à ce que plus rien ne manque.
            for (var grew = true; grew; )
            {
                grew = false;
                foreach (var system in new List<TimeSystem>(systems))
                    foreach (var world in Source.Worlds)
                        if (world.Id == system.WorldId && !worlds.Contains(world)) { worlds.Add(world); grew = true; }
                foreach (var world in new List<World>(worlds))
                    foreach (var system in Source.TimeSystems)
                        if (system.Id == world.ReferenceSystemId && !systems.Contains(system)) { systems.Add(system); grew = true; }
            }
            foreach (var system in systems)
            {
                var here = false;
                foreach (var mine in Target.TimeSystems) if (mine.Id == system.Id) here = true;
                if (!here) plan.Systems.Add(system);
            }
            foreach (var world in worlds)
            {
                var here = false;
                foreach (var mine in Target.Worlds) if (mine.Id == world.Id) here = true;
                if (!here) plan.Worlds.Add(world);
            }
        }

        private void PlanLexicon(Plan plan)
        {
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in Target.Lexicon) known.Add(entry.Word ?? "");
            foreach (var entry in Source.Lexicon)
            {
                if (known.Add(entry.Word ?? "")) plan.Words.Add(entry);
                else plan.WordsKept++;
            }
        }

        private void PlanFonts(Plan plan)
        {
            foreach (var family in FontFamiliesToTake()) plan.FontFamilies.Add(family);
            foreach (var family in SourceFontFamilies())
                if (ProjectFonts.Has(Target, family)) plan.FontKept.Add(family);
        }

        private List<string> SourceFontFamilies()
        {
            var families = new List<string>();
            foreach (var face in Source.FontFaces)
            {
                if (face == null || string.IsNullOrEmpty(face.Family) || !Source.FontFiles.ContainsKey(face.File ?? "")) continue;
                var known = false;
                foreach (var family in families) if (string.Equals(family, face.Family, StringComparison.OrdinalIgnoreCase)) known = true;
                if (!known) families.Add(face.Family);
            }
            return families;
        }

        private List<string> FontFamiliesToTake()
        {
            var families = new List<string>();
            foreach (var family in SourceFontFamilies()) if (!ProjectFonts.Has(Target, family)) families.Add(family);
            return families;
        }

        private long FontBytes(List<string> families)
        {
            long total = 0;
            foreach (var family in families) total += ProjectFonts.BytesOf(Source, family);
            return total;
        }

        // ================================================================ l'aperçu

        /// <summary>Combien d'éléments de la Pile la sélection emporte (ce qu'ils contiennent compris).</summary>
        public int TakenCount { get { return Compute().All.Count; } }

        public bool HasSelection
        {
            get
            {
                if (Checked.Count > 0) return true;
                foreach (var frame in CheckedFrames) if (FrameCount(frame) > 0) return true;
                return false;
            }
        }

        /// <summary>Ce que l'import fera, dit AVANT : ce qui suit, les polices, les conflits.</summary>
        public List<Note> Preview()
        {
            return Notes(Compute(), false);
        }

        private List<Note> Notes(Plan plan, bool done)
        {
            var notes = new List<Note>();
            var followers = new List<string>();
            if (plan.Styles.Count > 0 && !CheckedFrames.Contains(FrameStyles)) followers.Add(TimeSystem.Count(plan.Styles.Count, "style", "styles"));
            if (plan.Templates.Count + plan.Categories.Count > 0 && !CheckedFrames.Contains(FrameSheets))
                followers.Add(TimeSystem.Count(plan.Templates.Count + plan.Categories.Count, "modèle ou catégorie de fiches", "modèles et catégories de fiches"));
            if (plan.Systems.Count + plan.Worlds.Count > 0 && !CheckedFrames.Contains(FrameTime))
                followers.Add(TimeSystem.Count(plan.Systems.Count + plan.Worlds.Count, "calendrier ou monde", "calendriers et mondes"));
            if (plan.Images.Count > 0) followers.Add(TimeSystem.Count(plan.Images.Count, "image", "images"));
            if (followers.Count > 0)
                notes.Add(new Note { Text = (done ? "Ont suivi les éléments importés, parce qu'ils en ont besoin : " : "Suivront les éléments importés, parce qu'ils en ont besoin : ") + string.Join(", ", followers.ToArray()) + "." });

            // Les polices incorporées du projet source : toujours dites (Rémi).
            var families = SourceFontFamilies();
            if (families.Count > 0)
            {
                var size = Maps.SizeLabel(FontBytes(families));
                var named = TimeSystem.Count(families.Count, "police", "polices") + " (" + Names(families) + ", " + size + ")";
                if (!CheckedFrames.Contains(FrameFonts))
                    notes.Add(new Note { Text = "Le projet importé incorpore " + named + " : " + (families.Count > 1 ? "elles ne sont pas prises" : "elle n'est pas prise") + ". Cochez « Polices incorporées » pour que ce qui est importé garde ici sa mise en page.", Warning = plan.All.Count > 0 });
                else if (plan.FontFamilies.Count > 0)
                    notes.Add(new Note
                    {
                        Text = (done ? "Polices incorporées importées : " : "Polices incorporées à importer : ") + Names(plan.FontFamilies) + " (" + Maps.SizeLabel(FontBytes(plan.FontFamilies)) + ")."
                            + (done || Target.EmbedFonts ? "" : " L'incorporation des polices sera activée dans ce projet : ses propres polices seront incorporées au prochain enregistrement.")
                    });
                if (CheckedFrames.Contains(FrameFonts) && plan.FontKept.Count > 0)
                    notes.Add(new Note { Text = "Déjà incorporée" + (plan.FontKept.Count > 1 ? "s" : "") + " dans ce projet : " + Names(plan.FontKept) + ". C'est la version de ce projet qui est gardée ; si elle diffère, la mise en page de ce qui est importé peut bouger.", Warning = true });
            }

            if (plan.MissingRoots.Count > 0)
                notes.Add(new Note { Text = "Ce projet n'a pas de section « " + string.Join(" », « ", plan.MissingRoots.ToArray()) + " » : ces éléments ne peuvent pas être importés.", Warning = true });
            if (plan.Doubles.Count > 0)
                notes.Add(new Note { Text = TimeSystem.Count(plan.Doubles.Count, "élément existe déjà", "éléments existent déjà") + " dans ce projet sous le même identifiant (" + Titles(plan.Doubles) + ") : les deux projets ont la même origine. "
                    + (plan.Doubles.Count > 1 ? "Ils arrivent" : "Il arrive") + " en double, rien n'est remplacé.", Warning = true });
            if (plan.TitleClashes.Count > 0)
                notes.Add(new Note { Text = TimeSystem.Count(plan.TitleClashes.Count, "titre est déjà pris", "titres sont déjà pris") + " dans ce projet (" + Names(plan.TitleClashes) + ") : un lien [[titre]] mène au premier trouvé.", Warning = true });
            if (plan.StyleKept.Count > 0)
                notes.Add(new Note { Text = (plan.StyleKept.Count > 1 ? "Les styles " : "Le style ") + Names(plan.StyleKept) + (plan.StyleKept.Count > 1 ? " existent déjà ici et diffèrent" : " existe déjà ici et diffère")
                    + " : c'est celui de ce projet qui est gardé, le texte importé en prend l'allure.", Warning = true });
            if (plan.StyleFreed.Count > 0)
                notes.Add(new Note { Text = (plan.StyleFreed.Count > 1 ? "Les styles " : "Le style ") + Names(plan.StyleFreed) + (plan.StyleFreed.Count > 1 ? " appartenaient" : " appartenait") + " à un livre ou à un écrit qui n'est pas importé : "
                    + (plan.StyleFreed.Count > 1 ? "ils deviennent des styles" : "il devient un style") + " du projet.", Warning = true });
            if (plan.TemplateRenamed.Count > 0)
                notes.Add(new Note { Text = (plan.TemplateRenamed.Count > 1 ? "Les modèles de fiche " : "Le modèle de fiche ") + Names(plan.TemplateRenamed) + (plan.TemplateRenamed.Count > 1 ? " existent ici sous le même nom, avec d'autres champs : ils arrivent" : " existe ici sous le même nom, avec d'autres champs : il arrive")
                    + " à part, « (importé) ».", Warning = true });
            if (plan.TemplateKept.Count > 0)
                notes.Add(new Note { Text = (plan.TemplateKept.Count > 1 ? "Les modèles de fiche " : "Le modèle de fiche ") + Names(plan.TemplateKept) + (plan.TemplateKept.Count > 1 ? " ont changé" : " a changé") + " entre les deux projets : c'est celui de ce projet qui est gardé, un champ qu'il n'a plus ne se verra pas sur les fiches importées.", Warning = true });
            if (plan.WordsKept > 0)
                notes.Add(new Note { Text = TimeSystem.Count(plan.WordsKept, "mot du dictionnaire est déjà", "mots du dictionnaire sont déjà") + " dans ce projet : " + (plan.WordsKept > 1 ? "ceux" : "celui") + " de ce projet " + (plan.WordsKept > 1 ? "sont gardés." : "est gardé.") });
            if (plan.Dangling > 0)
                notes.Add(new Note { Text = TimeSystem.Count(plan.Dangling, "renvoi vise", "renvois visent") + " un élément qui n'est pas importé (une relation, un lien de frise ou de carte) : " + (plan.Dangling > 1 ? "ils resteront" : "il restera") + " sans cible.", Warning = true });
            return notes;
        }

        private static string Names(List<string> names)
        {
            var distinct = new List<string>();
            foreach (var name in names) if (!distinct.Contains(name)) distinct.Add(name);
            var shown = new List<string>();
            for (var i = 0; i < distinct.Count && i < 3; i++) shown.Add("« " + distinct[i] + " »");
            return string.Join(", ", shown.ToArray()) + (distinct.Count > 3 ? " et " + TimeSystem.Count(distinct.Count - 3, "autre", "autres") : "");
        }

        private static string Titles(List<BinderItem> items)
        {
            var names = new List<string>();
            foreach (var item in items) names.Add(string.IsNullOrEmpty(item.Title) ? "Sans titre" : item.Title);
            return Names(names);
        }

        // ================================================================ l'import

        /// <summary>Ce qui a été fait, de quoi le défaire et le refaire.</summary>
        public sealed class Outcome
        {
            internal Project Target;
            internal readonly List<KeyValuePair<BinderItem, BinderItem>> Placed = new List<KeyValuePair<BinderItem, BinderItem>>();
            internal readonly List<ParagraphStyle> Styles = new List<ParagraphStyle>();
            internal readonly List<SheetTemplate> Templates = new List<SheetTemplate>();
            internal readonly List<SheetCategory> Categories = new List<SheetCategory>();
            internal readonly List<TimeSystem> Systems = new List<TimeSystem>();
            internal readonly List<World> Worlds = new List<World>();
            internal readonly List<LexiconEntry> Words = new List<LexiconEntry>();
            internal readonly Dictionary<string, ProjectImage> Images = new Dictionary<string, ProjectImage>(StringComparer.Ordinal);
            internal readonly List<ProjectFontFace> Faces = new List<ProjectFontFace>();
            internal readonly Dictionary<string, byte[]> FontFiles = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            internal bool EmbedBefore, EmbedAfter;

            /// <summary>Les éléments posés à la racine de leur section (ce qu'ils contiennent les suit).</summary>
            public readonly List<BinderItem> Items = new List<BinderItem>();
            /// <summary>Tous les éléments importés, ce qu'ils contiennent compris.</summary>
            public int ItemCount;
            public int LostTiles;
            public int LostImages;
            public bool FontsChanged { get { return Faces.Count > 0 || EmbedBefore != EmbedAfter; } }
            public bool StylesChanged { get { return Styles.Count > 0; } }
            public bool Empty { get { return Placed.Count + Styles.Count + Templates.Count + Categories.Count + Systems.Count + Worlds.Count + Words.Count + Faces.Count == 0; } }
            public List<Note> Notes = new List<Note>();
            public string Summary = "";

            public void Reapply()
            {
                foreach (var pair in Placed)
                {
                    pair.Value.Parent = pair.Key;
                    if (!pair.Key.Children.Contains(pair.Value)) pair.Key.Children.Add(pair.Value);
                }
                foreach (var style in Styles) if (!Target.Styles.Styles.Contains(style)) Target.Styles.Styles.Add(style);
                foreach (var template in Templates) if (!Target.Templates.Contains(template)) Target.Templates.Add(template);
                foreach (var category in Categories) if (!Target.SheetCategories.Contains(category)) Target.SheetCategories.Add(category);
                foreach (var system in Systems) if (!Target.TimeSystems.Contains(system)) Target.TimeSystems.Add(system);
                foreach (var world in Worlds) if (!Target.Worlds.Contains(world)) Target.Worlds.Add(world);
                foreach (var word in Words) if (!Target.Lexicon.Contains(word)) Target.Lexicon.Add(word);
                foreach (var pair in Images) Target.Images[pair.Key] = pair.Value;
                foreach (var face in Faces) if (!Target.FontFaces.Contains(face)) Target.FontFaces.Add(face);
                foreach (var pair in FontFiles) Target.FontFiles[pair.Key] = pair.Value;
                Target.EmbedFonts = EmbedAfter;
                Target.ForgetIndex();
            }

            public void Revert()
            {
                foreach (var pair in Placed) pair.Key.Children.Remove(pair.Value);
                foreach (var style in Styles) Target.Styles.Styles.Remove(style);
                foreach (var template in Templates) Target.Templates.Remove(template);
                foreach (var category in Categories) Target.SheetCategories.Remove(category);
                foreach (var system in Systems) Target.TimeSystems.Remove(system);
                foreach (var world in Worlds) Target.Worlds.Remove(world);
                foreach (var word in Words) Target.Lexicon.Remove(word);
                foreach (var pair in Images) Target.Images.Remove(pair.Key);
                foreach (var face in Faces) Target.FontFaces.Remove(face);
                foreach (var pair in FontFiles)
                {
                    // Un fichier qu'une autre face du projet demande encore reste.
                    var needed = false;
                    foreach (var face in Target.FontFaces) if (face.File == pair.Key) needed = true;
                    if (!needed) Target.FontFiles.Remove(pair.Key);
                }
                Target.EmbedFonts = EmbedBefore;
                Target.ForgetIndex();
            }
        }

        /// <summary>Fait l'import. Le projet source ne doit plus servir ensuite : ses objets sont partis.</summary>
        public Outcome Apply()
        {
            var plan = Compute();
            var outcome = new Outcome { Target = Target, EmbedBefore = Target.EmbedFonts, EmbedAfter = Target.EmbedFonts };
            outcome.Notes = Notes(plan, true);

            // 1. Les éléments quittent le projet source.
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in plan.All) ids.Add(item.Id);
            foreach (var top in plan.Tops)
            {
                var root = top.RootCategory();
                var home = root == null ? null : Target.Category(root.CategoryKey);
                if (home == null) continue;
                if (top.Parent != null) top.Parent.Children.Remove(top);
                top.Parent = null;
                outcome.Placed.Add(new KeyValuePair<BinderItem, BinderItem>(home, top));
                outcome.Items.Add(top);
            }
            var moved = new List<BinderItem>();
            foreach (var pair in outcome.Placed) Gather(pair.Value, moved);
            outcome.ItemCount = moved.Count;

            // 2. Le cadre qui suit.
            foreach (var style in plan.Styles)
            {
                if (!style.IsGlobal && (style.OwnerId == null || !ids.Contains(style.OwnerId))) { style.Scope = ParagraphStyle.ScopeGlobal; style.OwnerId = null; }
                style.Shortcut = null; // un raccourci est l'affaire du projet qui reçoit
                outcome.Styles.Add(style);
            }
            foreach (var template in plan.Templates)
            {
                if (plan.TemplateRenamed.Contains(template.Name)) template.Name = template.Name + " (importé)";
                outcome.Templates.Add(template);
            }
            outcome.Categories.AddRange(plan.Categories);
            outcome.Systems.AddRange(plan.Systems);
            outcome.Worlds.AddRange(plan.Worlds);
            outcome.Words.AddRange(plan.Words);
            foreach (var id in plan.Images)
            {
                string renamed;
                var image = Source.Images[id];
                // Elle dort dans le fichier importé (A10 b) : ramenée en mémoire, pour ne plus tenir à lui.
                if (image != null && (!image.Data.Materialize() | !image.PrintData.Materialize())) outcome.LostImages++;
                outcome.Images[plan.Map.TryGetValue(id, out renamed) ? renamed : id] = image;
            }
            if (outcome.LostImages > 0)
                outcome.Notes.Add(new Note { Text = TimeSystem.Count(outcome.LostImages, "image n'a pas pu être relue", "images n'ont pas pu être relues") + " dans le fichier importé.", Warning = true });
            foreach (var family in plan.FontFamilies)
                foreach (var face in ProjectFonts.FacesOf(Source, family))
                {
                    byte[] bytes;
                    if (!Source.FontFiles.TryGetValue(face.File ?? "", out bytes) || bytes == null) continue;
                    outcome.Faces.Add(face);
                    if (!Target.FontFiles.ContainsKey(face.File)) outcome.FontFiles[face.File] = bytes;
                }
            if (outcome.Faces.Count > 0) outcome.EmbedAfter = true;

            // 3. Les identifiants à traduire (doubles, styles et modèles rattachés par le nom, images).
            if (plan.Map.Count > 0)
            {
                var seen = new HashSet<object>(ReferenceComparer.Instance);
                foreach (var item in moved) Remap(item, plan.Map, seen);
                foreach (var style in outcome.Styles) Remap(style, plan.Map, seen);
                foreach (var template in outcome.Templates) Remap(template, plan.Map, seen);
                foreach (var category in outcome.Categories) Remap(category, plan.Map, seen);
                foreach (var system in outcome.Systems) Remap(system, plan.Map, seen);
                foreach (var world in outcome.Worlds) Remap(world, plan.Map, seen);
            }

            // 4. Ce qui ne tient qu'au fichier source : les tuiles des cartes, ramenées en mémoire ;
            //    un gabarit de pages qui n'a pas suivi ne se cite plus.
            var templates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in moved) if (item.Kind == ItemKind.PageTemplate) templates.Add(item.Id);
            foreach (var item in moved)
            {
                if (item.Kind == ItemKind.Map && item.Map != null && item.Map.Tiles != null) outcome.LostTiles += item.Map.Tiles.Materialize();
                if (item.PageTemplateId != null && !templates.Contains(item.PageTemplateId) && !_targetIds.Contains(item.PageTemplateId)) item.PageTemplateId = null;
                item.Pinned = false;
            }
            if (outcome.LostTiles > 0)
                outcome.Notes.Add(new Note { Text = TimeSystem.Count(outcome.LostTiles, "tuile de carte n'a pas pu être relue", "tuiles de carte n'ont pas pu être relues") + " dans le fichier importé.", Warning = true });

            outcome.Reapply();
            outcome.Summary = Describe(outcome);
            _targetIds = null;
            _refs.Clear();
            return outcome;
        }

        private static void Gather(BinderItem item, List<BinderItem> into)
        {
            into.Add(item);
            foreach (var child in item.Children) Gather(child, into);
        }

        private static string Describe(Outcome outcome)
        {
            var parts = new List<string>();
            if (outcome.ItemCount > 0) parts.Add(TimeSystem.Count(outcome.ItemCount, "élément", "éléments"));
            if (outcome.Styles.Count > 0) parts.Add(TimeSystem.Count(outcome.Styles.Count, "style", "styles"));
            if (outcome.Templates.Count + outcome.Categories.Count > 0) parts.Add(TimeSystem.Count(outcome.Templates.Count + outcome.Categories.Count, "modèle ou catégorie de fiches", "modèles et catégories de fiches"));
            if (outcome.Systems.Count + outcome.Worlds.Count > 0) parts.Add(TimeSystem.Count(outcome.Systems.Count + outcome.Worlds.Count, "calendrier ou monde", "calendriers et mondes"));
            if (outcome.Words.Count > 0) parts.Add(TimeSystem.Count(outcome.Words.Count, "mot du dictionnaire", "mots du dictionnaire"));
            if (outcome.Faces.Count > 0) parts.Add(TimeSystem.Count(outcome.Faces.Count, "fichier de police", "fichiers de police"));
            return parts.Count == 0 ? "Rien à importer : tout était déjà dans ce projet." : "Importé : " + string.Join(", ", parts.ToArray()) + ".";
        }

        // ================================================================ lire et traduire les identifiants

        private static string Fold(string text)
        {
            return FrenchTokenizer.Fold((text ?? "").Trim()).ToLowerInvariant();
        }

        /// <summary>Deux objets du même type ont-ils les mêmes réglages simples (textes, nombres,
        /// bascules) ? L'identité, la portée et le raccourci ne comptent pas.</summary>
        private static bool FlatSame(object a, object b)
        {
            foreach (var field in FieldsOf(a.GetType()))
            {
                if (field.Name == "Id" || field.Name == "OwnerId" || field.Name == "Scope" || field.Name == "Shortcut" || field.Name == "Name") continue;
                var type = field.FieldType;
                if (type != typeof(string) && !type.IsValueType) continue;
                if (!Equals(field.GetValue(a), field.GetValue(b))) return false;
            }
            return true;
        }

        private static readonly Dictionary<Type, FieldInfo[]> FieldCache = new Dictionary<Type, FieldInfo[]>();

        private static FieldInfo[] FieldsOf(Type type)
        {
            lock (FieldCache)
            {
                FieldInfo[] fields;
                if (FieldCache.TryGetValue(type, out fields)) return fields;
                var kept = new List<FieldInfo>();
                foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (field.IsInitOnly || field.IsLiteral) continue;
                    // L'arbre se parcourt à part : ni le parent, ni les enfants.
                    if (type == typeof(BinderItem) && (field.Name == "Parent" || field.Name == "Children" || field.Name == "Title" || field.Name == "Synopsis" || field.Name == "Notes")) continue;
                    // Ce qui est écrit n'est jamais un identifiant : le texte d'un passage ne se traduit pas.
                    if (type == typeof(TextRun) && field.Name == "Text") continue;
                    var fieldType = field.FieldType;
                    if (fieldType == typeof(string) || typeof(IList).IsAssignableFrom(fieldType) || typeof(IDictionary).IsAssignableFrom(fieldType) || IsModel(fieldType)) kept.Add(field);
                }
                fields = kept.ToArray();
                FieldCache[type] = fields;
                return fields;
            }
        }

        private static bool IsModel(Type type)
        {
            return type.IsClass && type.Namespace != null && type.Namespace.StartsWith("Marabook", StringComparison.Ordinal);
        }

        /// <summary>Tout ce qu'un élément cite qui a l'allure d'un identifiant (un texte court, sans
        /// espace) : de quoi savoir quels styles, modèles, calendriers, images le suivent. Les images
        /// citées dans le Markdown d'une fiche (« image:ID ») en sont.</summary>
        private HashSet<string> RefsOf(BinderItem item)
        {
            HashSet<string> refs;
            if (_refs.TryGetValue(item.Id, out refs)) return refs;
            refs = new HashSet<string>(StringComparer.Ordinal);
            Collect(item, refs, new HashSet<object>(ReferenceComparer.Instance));
            if (item.Kind == ItemKind.Sheet && item.Document != null)
                foreach (var id in MarkdownDialect.StoredImageIds(item.Document.ToPlainText())) refs.Add(id);
            _refs[item.Id] = refs;
            return refs;
        }

        private static void Keep(string value, HashSet<string> refs)
        {
            if (value == null || value.Length == 0 || value.Length > 48 || value.IndexOf(' ') >= 0) return;
            refs.Add(value);
        }

        private static void Collect(object node, HashSet<string> refs, HashSet<object> seen)
        {
            if (node == null || !seen.Add(node)) return;
            var dictionary = node as IDictionary;
            if (dictionary != null)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    var key = entry.Key as string;
                    if (key != null) Keep(key, refs);
                    var text = entry.Value as string;
                    if (text != null) Keep(text, refs);
                    else if (entry.Value != null && !entry.Value.GetType().IsValueType) Collect(entry.Value, refs, seen);
                }
                return;
            }
            var list = node as IList;
            if (list != null)
            {
                if (node is byte[] || node is int[] || node is double[]) return;
                foreach (var element in list)
                {
                    var text = element as string;
                    if (text != null) Keep(text, refs);
                    else if (element != null && !element.GetType().IsValueType) Collect(element, refs, seen);
                }
                return;
            }
            if (!IsModel(node.GetType())) return;
            foreach (var field in FieldsOf(node.GetType()))
            {
                var value = field.GetValue(node);
                var text = value as string;
                if (text != null) Keep(text, refs);
                else if (value != null) Collect(value, refs, seen);
            }
        }

        /// <summary>Remplace, partout dans l'objet, chaque identifiant de la table par le sien : champs,
        /// listes, clés et valeurs des dictionnaires.</summary>
        private static void Remap(object node, Dictionary<string, string> map, HashSet<object> seen)
        {
            if (node == null || !seen.Add(node)) return;
            string renamed;
            var dictionary = node as IDictionary;
            if (dictionary != null)
            {
                var keys = new List<object>();
                foreach (var key in dictionary.Keys) keys.Add(key);
                foreach (var key in keys)
                {
                    var value = dictionary[key];
                    var text = value as string;
                    if (text != null) { if (map.TryGetValue(text, out renamed)) { value = renamed; dictionary[key] = renamed; } }
                    else if (value != null && !value.GetType().IsValueType) Remap(value, map, seen);
                    var name = key as string;
                    if (name != null && map.TryGetValue(name, out renamed) && !dictionary.Contains(renamed))
                    {
                        dictionary.Remove(key);
                        dictionary[renamed] = value;
                    }
                }
                return;
            }
            var list = node as IList;
            if (list != null)
            {
                if (node is byte[] || node is int[] || node is double[]) return;
                for (var i = 0; i < list.Count; i++)
                {
                    var text = list[i] as string;
                    if (text != null) { if (map.TryGetValue(text, out renamed) && !list.IsReadOnly) list[i] = renamed; }
                    else if (list[i] != null && !list[i].GetType().IsValueType) Remap(list[i], map, seen);
                }
                return;
            }
            if (!IsModel(node.GetType())) return;
            foreach (var field in FieldsOf(node.GetType()))
            {
                var value = field.GetValue(node);
                var text = value as string;
                if (text != null) { if (map.TryGetValue(text, out renamed)) field.SetValue(node, renamed); }
                else if (value != null) Remap(value, map, seen);
            }
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();
            bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
            int IEqualityComparer<object>.GetHashCode(object value) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value); }
        }
    }
}
