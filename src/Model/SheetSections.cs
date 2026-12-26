using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Marabook.Model
{
    /// <summary>UNE SECTION PERSONNALISÉE du Texte libre d'une fiche (23/12/2026,
    /// Rémi) : un bloc que Marabook calcule, posé dans le Markdown par un bouton
    /// de la barre — pas une notation qu'on écrit à la main. Dans la source elle
    /// tient sur UNE marque, « {{sorte|clé=valeur|…}} », que l'éditeur recouvre
    /// d'un bloc (résumé, modifier, supprimer) et que le rendu remplace par son
    /// contenu. Tout est dans la marque : rien de plus dans le .plot, la section
    /// suit un copier-coller, une annulation, une version.</summary>
    public class SheetSection
    {
        public string Kind = "";
        public int Start;   // offset de « {{ » dans la source
        public int End;     // offset APRÈS « }} »
        public string Raw = "";
        public List<KeyValuePair<string, string>> Values = new List<KeyValuePair<string, string>>();

        public string Get(string key)
        {
            foreach (var pair in Values) if (pair.Key == key) return pair.Value;
            return null;
        }
    }

    public static class SheetSections
    {
        /// <summary>La première sorte de section : l'agrégat (voir Aggregate).</summary>
        public const string AggregateKind = "agregat";

        public static readonly string[] Kinds = { AggregateKind };

        // Une marque ne contient ni accolade, ni crochet, ni retour à la ligne :
        // ses valeurs sont échappées (Escape) — jamais prise pour un [[lien]].
        private static readonly Regex Pattern = new Regex(@"\{\{(?<kind>[a-z]+)(?<args>(?:\|[^{}\[\]\n\r]*)?)\}\}");

        public static bool IsKnown(string kind)
        {
            return Array.IndexOf(Kinds, kind) >= 0;
        }

        /// <summary>Les sections d'une source, dans l'ordre. Une marque d'une
        /// sorte inconnue (un Marabook plus récent) reste du texte.</summary>
        public static List<SheetSection> Find(string source)
        {
            var found = new List<SheetSection>();
            if (string.IsNullOrEmpty(source) || source.IndexOf("{{", StringComparison.Ordinal) < 0) return found;
            foreach (Match m in Pattern.Matches(source))
            {
                var kind = m.Groups["kind"].Value;
                if (!IsKnown(kind)) continue;
                var section = new SheetSection { Kind = kind, Start = m.Index, End = m.Index + m.Length, Raw = m.Value };
                var args = m.Groups["args"].Value;
                if (args.Length > 0)
                    foreach (var part in args.Substring(1).Split('|'))
                    {
                        var equal = part.IndexOf('=');
                        if (equal <= 0) continue;
                        section.Values.Add(new KeyValuePair<string, string>(part.Substring(0, equal).Trim(), Unescape(part.Substring(equal + 1))));
                    }
                found.Add(section);
            }
            return found;
        }

        /// <summary>La section qui couvre l'offset (bords compris), ou null.</summary>
        public static SheetSection At(string source, int offset)
        {
            foreach (var section in Find(source))
                if (offset >= section.Start && offset <= section.End) return section;
            return null;
        }

        /// <summary>La marque d'une section : ce qu'on écrit dans la source.</summary>
        public static string Markup(string kind, IEnumerable<KeyValuePair<string, string>> values)
        {
            var sb = new StringBuilder("{{").Append(kind);
            if (values != null)
                foreach (var pair in values)
                {
                    if (string.IsNullOrEmpty(pair.Value)) continue;
                    sb.Append('|').Append(pair.Key).Append('=').Append(Escape(pair.Value));
                }
            return sb.Append("}}").ToString();
        }

        private const string Reserved = "%|{}[]=\n\r";

        public static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var sb = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                if (Reserved.IndexOf(c) >= 0) sb.Append('%').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static string Unescape(string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('%') < 0) return value ?? "";
            var sb = new StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                int code;
                if (value[i] == '%' && i + 2 < value.Length
                    && int.TryParse(value.Substring(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code))
                {
                    sb.Append((char)code);
                    i += 2;
                }
                else sb.Append(value[i]);
            }
            return sb.ToString();
        }

        /// <summary>La source où une section est remplacée par une autre marque
        /// (ou retirée : markup null — avec la ligne qu'elle occupait seule).
        /// Null si la section n'est plus là où on l'avait lue.</summary>
        public static string Replace(string source, SheetSection section, string markup)
        {
            source = source ?? "";
            if (section == null || section.Start < 0 || section.End > source.Length
                || string.CompareOrdinal(source, section.Start, section.Raw, 0, section.Raw.Length) != 0) return null;
            var start = section.Start;
            var end = section.End;
            if (markup == null && AloneOnLine(source, section))
            {
                if (end < source.Length && source[end] == '\n') end++;
                else if (start > 0 && source[start - 1] == '\n') start--;
            }
            return source.Substring(0, start) + (markup ?? "") + source.Substring(end);
        }

        /// <summary>La marque occupe-t-elle sa ligne à elle seule ?</summary>
        public static bool AloneOnLine(string source, SheetSection section)
        {
            source = source ?? "";
            var before = section.Start == 0 || source[section.Start - 1] == '\n';
            var after = section.End >= source.Length || source[section.End] == '\n' || source[section.End] == '\r';
            return before && after;
        }

        /// <summary>La source où chaque marque est blanchie, à longueur égale
        /// (le correcteur ne lit pas les identifiants d'une section).</summary>
        public static string Mask(string source)
        {
            if (string.IsNullOrEmpty(source)) return source ?? "";
            var sections = Find(source);
            if (sections.Count == 0) return source;
            var sb = new StringBuilder(source);
            foreach (var section in sections)
                for (var i = section.Start; i < section.End; i++) sb[i] = ' ';
            return sb.ToString();
        }

        /// <summary>La source DÉPLIÉE : chaque section remplacée par le Markdown
        /// de son contenu (un titre en gras, une liste de [[liens]]) — ce que
        /// lisent le rendu wiki et les exports, qui ne savent rien des sections.</summary>
        public static string Expand(string source, Project project, BinderItem host)
        {
            var sections = Find(source);
            if (sections.Count == 0) return source ?? "";
            var sb = new StringBuilder();
            var cursor = 0;
            foreach (var section in sections)
            {
                sb.Append(source, cursor, section.Start - cursor);
                if (sb.Length > 0 && sb[sb.Length - 1] != '\n') sb.Append("\n\n");
                sb.Append(Markdown(section, project, host));
                cursor = section.End;
                if (cursor < source.Length && source[cursor] != '\n' && source[cursor] != '\r') sb.Append("\n\n");
            }
            sb.Append(source, cursor, source.Length - cursor);
            return sb.ToString();
        }

        /// <summary>Le Markdown du contenu d'une section.</summary>
        public static string Markdown(SheetSection section, Project project, BinderItem host)
        {
            if (section == null || section.Kind != AggregateKind) return "";
            var aggregate = Aggregate.From(section);
            var sb = new StringBuilder();
            if (aggregate.Title.Length > 0) sb.Append("**").Append(aggregate.Title).Append("**\n\n");
            var entries = aggregate.Entries(project, host);
            if (entries.Count == 0) sb.Append("*Aucune fiche.*");
            for (var i = 0; i < entries.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append("- [[").Append(entries[i].Item.Title).Append("]]");
            }
            return sb.ToString();
        }
    }

    /// <summary>Une ligne d'un agrégat : la fiche, et d'où elle vient.</summary>
    public class AggregateEntry
    {
        public BinderItem Item;
        public bool Added;      // ajoutée à la main
        public bool Excluded;   // trouvée, mais écartée à la main
        public string Reason = ""; // ce qui l'a fait trouver (« Lieu de résidence : lien »)
    }

    /// <summary>L'AGRÉGAT (23/12/2026, Rémi) : une liste à puces de fiches
    /// FILTRÉE — « toutes les fiches de Personnages dont le champ Lieu de
    /// résidence cite Mànis », posée dans la fiche de Mànis ; ou qui parle une
    /// langue, dans la fiche de la langue. Une fiche « cite » la référence quand
    /// son champ la désigne (champ Fiche liée), porte un [[lien]] vers elle, ou —
    /// option « souple » — écrit simplement son nom. La liste se retouche à la
    /// main : des fiches écartées (une « Mànis délétère » qui n'est pas la
    /// ville), des fiches ajoutées.</summary>
    public class Aggregate
    {
        public string Title = "";
        public string CategoryId;   // la catégorie parcourue (ses sous-catégories comprises) ; null = toutes les fiches
        public string Field;        // l'id d'un champ du modèle, ou son nom ; null = n'importe quel champ
        public string TargetId;     // la fiche de référence ; null = la fiche qui porte l'agrégat
        public string Text;         // à la place d'une fiche : un texte à trouver dans le champ
        public bool Loose;          // le nom de la référence compte même sans lien
        public List<string> Excluded = new List<string>();
        public List<string> Added = new List<string>();

        public static Aggregate From(SheetSection section)
        {
            var aggregate = new Aggregate();
            if (section == null) return aggregate;
            aggregate.Title = (section.Get("titre") ?? "").Trim();
            aggregate.CategoryId = NullIfEmpty(section.Get("cat"));
            aggregate.Field = NullIfEmpty(section.Get("champ"));
            aggregate.TargetId = NullIfEmpty(section.Get("fiche"));
            aggregate.Text = NullIfEmpty(section.Get("texte"));
            aggregate.Loose = section.Get("souple") == "1";
            aggregate.Excluded = Ids(section.Get("sans"));
            aggregate.Added = Ids(section.Get("plus"));
            return aggregate;
        }

        public string Markup()
        {
            var values = new List<KeyValuePair<string, string>>();
            values.Add(new KeyValuePair<string, string>("titre", (Title ?? "").Trim()));
            values.Add(new KeyValuePair<string, string>("cat", CategoryId));
            values.Add(new KeyValuePair<string, string>("champ", Field));
            if (!string.IsNullOrEmpty(Text)) values.Add(new KeyValuePair<string, string>("texte", Text));
            else values.Add(new KeyValuePair<string, string>("fiche", TargetId));
            if (Loose && string.IsNullOrEmpty(Text)) values.Add(new KeyValuePair<string, string>("souple", "1"));
            values.Add(new KeyValuePair<string, string>("sans", string.Join(",", Excluded.ToArray())));
            values.Add(new KeyValuePair<string, string>("plus", string.Join(",", Added.ToArray())));
            return SheetSections.Markup(SheetSections.AggregateKind, values);
        }

        private static string NullIfEmpty(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static List<string> Ids(string value)
        {
            var ids = new List<string>();
            if (string.IsNullOrEmpty(value)) return ids;
            foreach (var part in value.Split(','))
            {
                var id = part.Trim();
                if (id.Length > 0 && !ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        /// <summary>La fiche de référence : celle qu'on a choisie, sinon celle
        /// qui porte l'agrégat ; null quand la référence est un texte (ou que
        /// la fiche choisie a disparu).</summary>
        public BinderItem Target(Project project, BinderItem host)
        {
            if (!string.IsNullOrEmpty(Text)) return null;
            if (string.IsNullOrEmpty(TargetId)) return host;
            return project == null ? null : FieldKinds.SheetOf(TargetId, project);
        }

        /// <summary>Le nom du champ visé, tel qu'on le lit (« Lieu de
        /// résidence ») ; "" = n'importe quel champ.</summary>
        public string FieldName(Project project)
        {
            if (string.IsNullOrEmpty(Field)) return "";
            if (project != null)
            {
                foreach (var template in project.Templates)
                    foreach (var field in template.Fields)
                        if (field.Id == Field) return field.Name;
                foreach (var category in project.SheetCategories)
                    foreach (var field in category.ExtraFields)
                        if (field.Id == Field) return field.Name;
            }
            return Field;
        }

        /// <summary>Ce que l'agrégat liste, en une phrase : « Personnages dont
        /// « Lieu de résidence » cite Mànis ».</summary>
        public string Describe(Project project, BinderItem host)
        {
            var category = project == null || CategoryId == null ? null : project.FindSheetCategory(CategoryId);
            var who = CategoryId == null ? "Toutes les fiches" : category != null ? "Fiches « " + project.CategoryPath(category) + " »" : "Fiches d'une catégorie disparue";
            var field = FieldName(project);
            var where = field.Length == 0 ? "dont un champ" : "dont « " + field + " »";
            string what;
            if (!string.IsNullOrEmpty(Text)) what = "contient « " + Text + " »";
            else
            {
                var target = Target(project, host);
                what = target == null ? "cite une fiche disparue" : "cite " + target.Title + (Loose ? " (nom seul compris)" : "");
            }
            return who + " " + where + " " + what;
        }

        /// <summary>Tout ce que l'agrégat sait : les fiches trouvées (celles
        /// qu'on a écartées restent dans la liste, marquées) et les fiches
        /// ajoutées, par titre. La fiche qui porte l'agrégat, la référence et
        /// la corbeille n'y sont jamais.</summary>
        public List<AggregateEntry> All(Project project, BinderItem host)
        {
            var entries = new List<AggregateEntry>();
            if (project == null) return entries;
            var target = Target(project, host);
            var seen = new HashSet<string>();
            if (target != null || !string.IsNullOrEmpty(Text))
                foreach (var item in project.AllItems())
                {
                    if (item.Kind != ItemKind.Sheet || ReferenceEquals(item, host) || ReferenceEquals(item, target)) continue;
                    if (InTrash(item) || !InCategory(project, item)) continue;
                    var reason = Match(project, item, target);
                    if (reason == null) continue;
                    seen.Add(item.Id);
                    entries.Add(new AggregateEntry { Item = item, Reason = reason, Excluded = Excluded.Contains(item.Id) });
                }
            foreach (var id in Added)
            {
                if (seen.Contains(id)) continue;
                var item = project.FindById(id);
                if (item == null || item.Kind != ItemKind.Sheet || InTrash(item) || ReferenceEquals(item, host)) continue;
                seen.Add(id);
                entries.Add(new AggregateEntry { Item = item, Added = true, Reason = "ajoutée à la main" });
            }
            entries.Sort(delegate(AggregateEntry a, AggregateEntry b)
            {
                return string.Compare(a.Item.Title, b.Item.Title, StringComparison.CurrentCultureIgnoreCase);
            });
            return entries;
        }

        /// <summary>Ce que l'agrégat MONTRE : All, sans les écartées.</summary>
        public List<AggregateEntry> Entries(Project project, BinderItem host)
        {
            var all = All(project, host);
            all.RemoveAll(delegate(AggregateEntry entry) { return entry.Excluded; });
            return all;
        }

        private static bool InTrash(BinderItem item)
        {
            var root = item.RootCategory();
            return root != null && root.CategoryKey == Project.KeyTrash;
        }

        private bool InCategory(Project project, BinderItem item)
        {
            if (CategoryId == null) return true;
            var category = project.SheetCategoryOf(item);
            while (category != null)
            {
                if (category.Id == CategoryId) return true;
                category = project.ParentOf(category);
            }
            return false;
        }

        /// <summary>Pourquoi cette fiche est de l'agrégat (« Lieu de
        /// résidence »), ou null si elle n'en est pas.</summary>
        private string Match(Project project, BinderItem item, BinderItem target)
        {
            var template = project.TemplateOf(item);
            string wantedName = null;
            if (!string.IsNullOrEmpty(Field))
            {
                wantedName = Field;
                if (template != null)
                    foreach (var field in template.Fields)
                        if (field.Id == Field) { wantedName = field.Name; break; }
                if (wantedName == Field) wantedName = FieldName(project);
            }
            if (template != null)
                foreach (var field in template.Fields)
                {
                    if (wantedName != null && field.Id != Field && !Links.SameTitle(field.Name, wantedName)) continue;
                    string value;
                    if (!item.FieldValues.TryGetValue(field.Id, out value)) continue;
                    if (Cites(project, field.Kind, value, target)) return field.Name;
                }
            foreach (var info in item.FreeInfo)
            {
                if (info == null) continue;
                if (wantedName != null && !Links.SameTitle(info.Title, wantedName)) continue;
                if (Cites(project, info.Kind, info.Value, target)) return info.Title;
            }
            return null;
        }

        private bool Cites(Project project, string kind, string value, BinderItem target)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            var isSheet = FieldKinds.Normalize(kind) == FieldKinds.Sheet;
            if (target == null)
            {
                // Référence = un texte : on le cherche dans ce que le champ donne à lire.
                var shown = isSheet ? FieldKinds.Display(kind, value, project) : Links.Strip(value);
                return ContainsName(shown, Text);
            }
            if (isSheet) return value == target.Id;
            var title = target.Title ?? "";
            if (title.Trim().Length == 0) return false;
            if (Links.LinksTo(value, title)) return true;
            return Loose && ContainsName(Links.Strip(value), title);
        }

        /// <summary>Le nom figure-t-il dans le texte, en mots entiers ? Casse
        /// et accents ignorés (« manis » trouve « Mànis », pas « Mànisien »).</summary>
        public static bool ContainsName(string text, string name)
        {
            var hay = Fold(text);
            var needle = Fold(name).Trim();
            if (needle.Length == 0 || hay.Length < needle.Length) return false;
            var from = 0;
            while (true)
            {
                var at = hay.IndexOf(needle, from, StringComparison.Ordinal);
                if (at < 0) return false;
                var before = at == 0 || !char.IsLetterOrDigit(hay[at - 1]);
                var end = at + needle.Length;
                var after = end >= hay.Length || !char.IsLetterOrDigit(hay[end]);
                if (before && after) return true;
                from = at + 1;
            }
        }

        private static string Fold(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var decomposed = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (var c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
    }
}
