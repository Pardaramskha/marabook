using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Marabook.Correction;
using Marabook.Correction.Grammalecte;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>La chaîne de correction du banc d'essai (2.2.0, lot 0) : les vérificateurs que
    /// l'application allume d'office — orthographe et néologismes, familier, grammaire — derrière
    /// le même pilote qu'elle. Chaque vérificateur est gardé : une exception ne remonte jamais avec
    /// son message (il peut citer le paragraphe), il n'en reste que le type, la règle et la ligne.</summary>
    public sealed class BenchChain : IDisposable
    {
        public sealed class Error
        {
            public string Type = "";
            public string Checker = "";
            public int Line;
        }

        private readonly CheckerHost _host = new CheckerHost();
        private readonly DialogueProofChecker _dialogues;

        /// <summary>La norme de la dernière réplique, pour les phrases du banc public écrites dans l'autre norme.</summary>
        public DialogueQuote DialogueNorm
        {
            get { return _dialogues.Norm; }
            set { if (_dialogues.Norm != value) { _dialogues.Norm = value; _host.InvalidateCache(); } }
        }
        private readonly List<GrammalecteBridge> _bridges = new List<GrammalecteBridge>();
        private readonly Dictionary<TextParagraph, int> _lines
            = new Dictionary<TextParagraph, int>(ReferenceEqualityComparer.Instance);
        private readonly object _gate = new object();
        private readonly List<Error> _errors = new List<Error>();
        private readonly Func<string, bool> _knownBefore;
        private readonly StyleSheet _styles = new StyleSheet();

        /// <summary>Ce qui tourne vraiment : sans dictionnaire, sans Python, le vérificateur manque
        /// et le banc le dit au lieu de compter zéro.</summary>
        public readonly bool Spelling;
        public readonly bool Grammar;
        public int Processes { get { return _bridges.Count; } }

        /// <summary>Les identifiants des vérificateurs de la chaîne : ils ont le droit de paraître en console.</summary>
        public List<string> CheckerIds
        {
            get
            {
                var ids = new List<string>();
                foreach (var checker in _host.Checkers) ids.Add(checker.Id);
                return ids;
            }
        }

        /// <param name="processes">Combien de processus Grammalecte de front (la grammaire fait
        /// l'essentiel de la durée).</param>
        /// <param name="extra">Des vérificateurs de plus, pour les essais du banc lui-même.</param>
        public BenchChain(int processes, IList<IChecker> extra) : this(processes, extra, false) { }

        /// <param name="silenced">Compter aussi les règles de Grammalecte que Marabook jette à la source
        /// (GrammarChecker.IsHouseTypography), sous le nom « tue:… » : de quoi expliquer un écart avec une
        /// mesure prise sur Grammalecte seul.</param>
        public BenchChain(int processes, IList<IChecker> extra, bool silenced)
        {
            _knownBefore = FrenchTokenizer.KnownWord;
            var engine = SpellDictionary.Default;
            if (engine != null)
            {
                var spell = new SpellChecker(engine);
                spell.Neologisms = true;
                _host.Add(new Guard(this, spell));
                // Le critère du tokeniseur, comme dans l'éditeur : la même connaissance que l'orthographe.
                FrenchTokenizer.KnownWord = delegate(string word) { return engine.Accepts(word) || spell.IsLearned(word); };
                Spelling = true;
            }
            _host.Add(new Guard(this, new FamiliarChecker()));
            // Les dialogues, à la norme du profil d'office (guillemet avant l'incise).
            _dialogues = new DialogueProofChecker { Norm = ProofProfile.Roman().Quote };
            _host.Add(new Guard(this, _dialogues));
            // Les locutions et les petits signes (lot 4).
            _host.Add(new Guard(this, new LocutionChecker()));
            if (File.Exists(GrammalecteBridge.PythonPath) && File.Exists(GrammalecteBridge.ScriptPath))
            {
                var checkers = new List<GrammarChecker>();
                for (var i = 0; i < Math.Max(1, processes); i++)
                {
                    var bridge = new GrammalecteBridge();
                    _bridges.Add(bridge);
                    var grammar = new GrammarChecker(bridge);
                    grammar.GrammarEnabled = true;
                    grammar.TypographyEnabled = false;
                    checkers.Add(grammar);
                }
                _host.Add(new DeferredGuard(this, checkers, silenced ? _bridges : null));
                Grammar = true;
            }
            if (extra != null)
                foreach (var checker in extra) _host.Add(new Guard(this, checker));
        }

        /// <summary>Les exceptions attrapées depuis le dernier appel, puis oubliées.</summary>
        public List<Error> TakeErrors()
        {
            lock (_gate)
            {
                var taken = new List<Error>(_errors);
                _errors.Clear();
                return taken;
            }
        }

        /// <summary>Tous les signalements d'un texte, un paragraphe par ligne. Attend la grammaire :
        /// le pilote ne l'attend jamais, le banc si.</summary>
        public List<Finding> Analyze(IList<string> lines)
        {
            var document = new TextDocument();
            lock (_gate)
            {
                _lines.Clear();
                for (var i = 0; i < lines.Count; i++)
                {
                    var paragraph = new TextParagraph();
                    paragraph.Runs.Add(new TextRun { Text = lines[i] ?? "" });
                    document.Paragraphs.Add(paragraph);
                    _lines[paragraph] = i + 1;
                }
            }
            List<Finding> findings = null;
            for (var round = 0; round < 200; round++)
            {
                findings = _host.Run(document, _styles);
                if (_host.PendingDeferred == 0)
                {
                    // Rien en vol : une dernière passe ne lit plus que le cache. Si elle relance
                    // quelque chose, c'est qu'une réponse est arrivée entre-temps : on reprend.
                    findings = _host.Run(document, _styles);
                    if (_host.PendingDeferred == 0) return findings;
                }
                while (_host.PendingDeferred > 0) Thread.Sleep(5);
            }
            Report("Incomplet", "banc", null);
            return findings ?? new List<Finding>();
        }

        private void Report(string type, string checker, TextParagraph paragraph)
        {
            lock (_gate)
            {
                int line;
                if (paragraph == null || !_lines.TryGetValue(paragraph, out line)) line = 0;
                _errors.Add(new Error { Type = type, Checker = checker, Line = line });
            }
        }

        private void Report(Exception error, string checker, TextParagraph paragraph)
        {
            var aggregate = error as AggregateException;
            if (aggregate != null && aggregate.InnerException != null) error = aggregate.InnerException;
            Report(error.GetType().Name, checker, paragraph);
        }

        public void Dispose()
        {
            _host.CancelDeferred();
            foreach (var bridge in _bridges)
                try { bridge.Dispose(); } catch { }
            _bridges.Clear();
            FrenchTokenizer.KnownWord = _knownBefore;
        }

        /// <summary>Un vérificateur gardé : même identifiant (c'est la clé du cache du pilote),
        /// mêmes signalements, jamais d'exception.</summary>
        private sealed class Guard : IChecker
        {
            private readonly BenchChain _chain;
            private readonly IChecker _inner;

            public Guard(BenchChain chain, IChecker inner)
            {
                _chain = chain;
                _inner = inner;
            }

            public string Id { get { return _inner.Id; } }
            public string Label { get { return _inner.Label; } }
            public FindingCategory Category { get { return _inner.Category; } }
            public CheckerScope Scope { get { return _inner.Scope; } }

            public List<Finding> Check(TextDocument document, StyleSheet styles)
            {
                try { return _inner.Check(document, styles) ?? new List<Finding>(); }
                catch (Exception error)
                {
                    _chain.Report(error, _inner.Id, null);
                    return new List<Finding>();
                }
            }

            public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
            {
                try { return _inner.CheckParagraph(paragraph, styles) ?? new List<Finding>(); }
                catch (Exception error)
                {
                    _chain.Report(error, _inner.Id, paragraph);
                    return new List<Finding>();
                }
            }
        }

        /// <summary>La grammaire gardée, servie par plusieurs processus à tour de rôle. Une demande
        /// qui échoue rend une liste vide, que le pilote garde : elle ne repart pas en boucle.</summary>
        private sealed class DeferredGuard : IDeferredChecker
        {
            private readonly BenchChain _chain;
            private readonly List<GrammarChecker> _inners;
            private readonly List<GrammalecteBridge> _raw;
            private int _next;

            public DeferredGuard(BenchChain chain, List<GrammarChecker> inners, List<GrammalecteBridge> raw)
            {
                _chain = chain;
                _inners = inners;
                _raw = raw;
            }

            public string Id { get { return _inners[0].Id; } }
            public string Label { get { return _inners[0].Label; } }
            public FindingCategory Category { get { return _inners[0].Category; } }
            public CheckerScope Scope { get { return CheckerScope.ParagraphLocal; } }

            public List<Finding> Check(TextDocument document, StyleSheet styles)
            {
                throw new NotSupportedException();
            }

            public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
            {
                throw new NotSupportedException();
            }

            public async Task<List<Finding>> CheckParagraphAsync(TextParagraph paragraph, StyleSheet styles, CancellationToken token)
            {
                try
                {
                    var turn = (Interlocked.Increment(ref _next) & int.MaxValue) % _inners.Count;
                    if (_raw == null)
                        return await _inners[turn].CheckParagraphAsync(paragraph, styles, token).ConfigureAwait(false)
                            ?? new List<Finding>();
                    // Le même chemin que GrammarChecker, sans le tri des règles tues : elles changent de nom.
                    var flat = PivotEdit.FlatText(paragraph);
                    if (flat.Trim().Length == 0) return new List<Finding>();
                    var mapper = OffsetMapper.Build(flat);
                    var errors = await _raw[turn].CheckAsync(mapper.Sent, GrammalecteOptions.Effective(null, true, false), token).ConfigureAwait(false);
                    foreach (var error in errors)
                        if (GrammarChecker.IsHouseTypography(error.RuleId))
                            error.RuleId = "tue:" + Bench.RuleName(error.RuleId).Replace("_", "-");
                    return GrammarChecker.ToFindings(errors, mapper);
                }
                catch (Exception error)
                {
                    _chain.Report(error, Id, paragraph);
                    return new List<Finding>();
                }
            }
        }
    }

    /// <summary>Une faute connue du banc privé (une ligne de fautes.tsv).</summary>
    public sealed class BenchFault
    {
        public string Id = "";
        public string Version = "";
        public int Line;      // à partir de 1
        public int Start;     // caractères, à partir de 0
        public int End;
        public string Family = "";
        public string Category = "";
        public string Wrong = "";
        public bool Spelling { get { return Category.StartsWith("o", StringComparison.OrdinalIgnoreCase); } }
    }

    /// <summary>Le banc d'essai du correcteur (2.2.0, lot 0) — <c>--banc &lt;dossier&gt;</c>. Il parcourt
    /// les sous-dossiers d'un dossier PRIVÉ, hors de tout dépôt : des textes (texte.txt ou V*.txt, un
    /// paragraphe par ligne) et, s'il existe, fautes.tsv. La console ne reçoit QUE des nombres et des
    /// identifiants de règles : jamais un mot, un extrait, un message d'exception. Le détail, pour qui
    /// possède les textes, s'écrit à côté d'eux (fichiers « banc-… »).</summary>
    public static class Bench
    {
        public sealed class Options
        {
            public string Folder;
            /// <summary>Tire trente alertes de cette règle, à juger (fichier banc-a-juger-….md).</summary>
            public string Judge;
            public int Processes = Math.Max(1, Math.Min(6, Environment.ProcessorCount / 2));
            /// <summary>Garder les nombres de ce tour pour la comparaison du suivant.</summary>
            public bool Remember = true;
            /// <summary>Des comptes de plus sur fautes.tsv : où tombent les extraits par rapport aux positions.</summary>
            public bool Diagnostic;
            /// <summary>Compter aussi les règles que Marabook jette à la source (voir BenchChain).</summary>
            public bool Silenced;
            public IList<IChecker> Extra;
        }

        public const int JudgeSeed = 20261230;
        public const int JudgeCount = 30;
        public const string NumbersFile = "banc-derniers-nombres.tsv";
        public const string HistoryFile = "banc-historique.tsv";

        /// <summary>L'entrée de la ligne de commande. Rend le code de sortie.</summary>
        public static int Main(string[] args, TextWriter output)
        {
            var options = new Options();
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                var next = i + 1 < args.Length ? args[i + 1] : null;
                if (arg == "--banc" && next != null) { options.Folder = next; i++; }
                else if (arg == "--juger" && next != null) { options.Judge = next; i++; }
                else if (arg == "--processus" && next != null)
                {
                    int count;
                    if (int.TryParse(next, out count) && count > 0) options.Processes = Math.Min(count, 16);
                    i++;
                }
                else if (arg == "--sans-memoire") options.Remember = false;
                else if (arg == "--diagnostic") options.Diagnostic = true;
                else if (arg == "--regles-tues") { options.Silenced = true; options.Remember = false; }
                else
                {
                    output.WriteLine("Usage : --banc <dossier> [--juger <règle>] [--processus <n>] [--sans-memoire] [--diagnostic] [--regles-tues]");
                    return 2;
                }
            }
            // Une exception qui échapperait au banc ne doit pas plus parler qu'une autre.
            UnhandledExceptionEventHandler silent = delegate(object sender, UnhandledExceptionEventArgs e)
            {
                output.WriteLine("banc : erreur non rattrapée (" + (e.ExceptionObject == null ? "?" : e.ExceptionObject.GetType().Name) + ")");
                output.Flush();
                Environment.Exit(3);
            };
            AppDomain.CurrentDomain.UnhandledException += silent;
            try { return Run(options, output); }
            finally { AppDomain.CurrentDomain.UnhandledException -= silent; }
        }

        /// <summary>Pourquoi ce dossier est refusé, ou null. Le banc privé ne se joue ni depuis un
        /// dépôt, ni par un chemin relatif (il dépendrait du dossier courant, souvent le dépôt), ni
        /// par un lien (il cacherait où sont vraiment les textes).</summary>
        public static string Refusal(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return "aucun dossier donné";
            if (!Path.IsPathFullyQualified(folder)) return "chemin relatif : donne le chemin complet du banc";
            string full;
            try { full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch { return "chemin illisible"; }
            if (!Directory.Exists(full)) return "dossier introuvable";
            if (IsLink(full)) return "lien symbolique : donne le vrai dossier";
            var real = RealPath(full);
            if (real == null) return "lien symbolique illisible";
            foreach (var path in new[] { full, real })
            {
                for (var folderUp = path; !string.IsNullOrEmpty(folderUp); folderUp = Path.GetDirectoryName(folderUp))
                    if (Directory.Exists(Path.Combine(folderUp, ".git")) || File.Exists(Path.Combine(folderUp, ".git")))
                        return "dossier dans un dépôt : le banc privé reste hors de tout dépôt";
                var repository = RepositoryRoot();
                if (repository != null && IsUnder(path, repository))
                    return "dossier dans le dépôt de Marabook : le banc privé reste hors du dépôt";
            }
            try
            {
                foreach (var entry in Directory.GetFileSystemEntries(full))
                {
                    if (IsLink(entry)) return "lien symbolique dans le banc";
                    if (!Directory.Exists(entry)) continue;
                    foreach (var file in Directory.GetFileSystemEntries(entry))
                        if (IsLink(file)) return "lien symbolique dans le banc";
                }
            }
            catch { return "dossier illisible"; }
            return null;
        }

        private static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return true; }
        }

        /// <summary>Le chemin sans aucun lien : chaque composant qui est un lien (ou une jonction)
        /// est remplacé par sa cible. Null si une cible ne se lit pas.</summary>
        private static string RealPath(string full)
        {
            try
            {
                var root = Path.GetPathRoot(full) ?? "";
                var current = root;
                var parts = full.Substring(root.Length).Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                    StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in parts)
                {
                    current = Path.Combine(current, part);
                    if (!IsLink(current)) continue;
                    var target = Directory.ResolveLinkTarget(current, true);
                    if (target == null) continue;
                    current = Path.GetFullPath(target.FullName);
                }
                return current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch { return null; }
        }

        private static string RepositoryRoot()
        {
            for (var folder = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
                if (Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git"))) return folder;
            return null;
        }

        private static bool IsUnder(string path, string root)
        {
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return path.Equals(root, comparison) || path.StartsWith(root + Path.DirectorySeparatorChar, comparison);
        }

        // ------------------------------------------------------------------ le tour

        private sealed class TextFile
        {
            public string Name = "";
            public List<string> Lines = new List<string>();
            public List<Finding> Findings = new List<Finding>();
            public int Words;
            public int Unknown;
        }

        public static int Run(Options options, TextWriter output)
        {
            var refusal = Refusal(options.Folder);
            if (refusal != null)
            {
                output.WriteLine("banc refusé : " + refusal + ".");
                return 2;
            }
            var root = Path.GetFullPath(options.Folder);
            var clock = Stopwatch.StartNew();
            var numbers = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var before = ReadNumbers(Path.Combine(root, NumbersFile));
            var folders = new List<string>();
            try
            {
                folders.AddRange(Directory.GetDirectories(root));
                folders.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception error)
            {
                output.WriteLine("banc : dossier illisible (" + error.GetType().Name + ").");
                return 3;
            }
            BenchChain chain;
            try { chain = new BenchChain(options.Processes, options.Extra, options.Silenced); }
            catch (Exception error)
            {
                output.WriteLine("banc : la chaîne de correction ne démarre pas (" + error.GetType().Name + ").");
                return 3;
            }
            var failures = 0;
            using (chain)
            {
                output.WriteLine("== banc d'essai : orthographe " + (chain.Spelling ? "oui" : "ABSENTE") + ", familier oui, grammaire "
                    + (chain.Grammar ? "oui (" + chain.Processes + " processus)" : "ABSENTE"));
                var played = 0;
                foreach (var folder in folders)
                {
                    var name = Path.GetFileName(folder);
                    try
                    {
                        if (RunFolder(folder, SafeId(name), chain, options, numbers, before, output)) played++;
                    }
                    catch (Exception error)
                    {
                        failures++;
                        output.WriteLine("-- " + SafeId(name) + " : erreur (" + error.GetType().Name + ")");
                    }
                }
                if (played == 0) output.WriteLine("Aucun sous-dossier avec un texte (texte.txt ou V*.txt).");
            }
            clock.Stop();
            var seconds = (int)Math.Round(clock.Elapsed.TotalSeconds);
            output.WriteLine("-- durée : " + seconds + " s" + Delta(before, "durée", seconds, " s"));
            numbers["durée"] = seconds;
            if (options.Remember)
            {
                try
                {
                    WriteNumbers(Path.Combine(root, NumbersFile), numbers);
                    AppendHistory(Path.Combine(root, HistoryFile), numbers);
                }
                catch (Exception error)
                {
                    output.WriteLine("banc : nombres non gardés (" + error.GetType().Name + ").");
                }
            }
            return failures == 0 ? 0 : 3;
        }

        private static bool RunFolder(string folder, string name, BenchChain chain, Options options,
            SortedDictionary<string, int> numbers, Dictionary<string, int> before, TextWriter output)
        {
            var files = new List<TextFile>();
            var paths = new List<string>();
            foreach (var path in Directory.GetFiles(folder, "*.txt"))
            {
                var fileName = Path.GetFileName(path);
                if (fileName.StartsWith("banc-", StringComparison.OrdinalIgnoreCase)) continue;
                if (fileName.Equals("texte.txt", StringComparison.OrdinalIgnoreCase)
                    || fileName.StartsWith("V", StringComparison.OrdinalIgnoreCase)) paths.Add(path);
            }
            paths.Sort(StringComparer.OrdinalIgnoreCase);
            if (paths.Count == 0) return false;
            output.WriteLine();
            output.WriteLine("-- " + name);
            foreach (var path in paths)
            {
                var file = new TextFile { Name = Path.GetFileName(path), Lines = ReadLines(path) };
                files.Add(file);
                file.Findings = chain.Analyze(file.Lines);
                foreach (var line in file.Lines) file.Words += CountWords(line);
                var unknown = new HashSet<string>(StringComparer.Ordinal);
                foreach (var finding in file.Findings)
                    if (finding.RuleId == "spelling" && finding.Word.Length > 0) unknown.Add(FrenchTokenizer.Fold(finding.Word));
                file.Unknown = unknown.Count;
                var key = name + "|" + SafeId(file.Name) + "|";
                numbers[key + "alertes"] = file.Findings.Count;
                numbers[key + "inconnus"] = file.Unknown;
                output.WriteLine("   " + SafeId(file.Name) + " : " + file.Lines.Count + " paragraphes, " + file.Words + " mots, "
                    + file.Findings.Count + " alertes" + Delta(before, key + "alertes", file.Findings.Count, "")
                    + ", " + file.Unknown + " mots inconnus différents" + Delta(before, key + "inconnus", file.Unknown, ""));
                foreach (var error in chain.TakeErrors())
                    output.WriteLine("      exception : " + SafeId(error.Type) + ", règle " + RuleLabel(error.Checker, chain.CheckerIds) + ", ligne " + error.Line);
                // La cohérence du livre (lot 6) : le texte comparé à lui-même. Des comptes de paires, par famille.
                var engine = SpellDictionary.Default;
                var pairs = Coherence.Find(new List<CoherenceText> { new CoherenceText { Id = "banc", Title = "banc", Paragraphs = file.Lines } }, new Coherence.Knowledge
                {
                    Known = engine == null ? (Func<string, bool>)null : delegate(string word) { return engine.Accepts(word); }
                });
                var families = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (var pair in pairs)
                {
                    int n;
                    families.TryGetValue(pair.Family, out n);
                    families[pair.Family] = n + 1;
                }
                var detail = new List<string>();
                foreach (var family in families) detail.Add(family.Key + " " + family.Value);
                numbers[key + "paires"] = pairs.Count;
                output.WriteLine("      cohérence : " + pairs.Count + " paires" + Delta(before, key + "paires", pairs.Count, "")
                    + (detail.Count > 0 ? " (" + string.Join(", ", detail.ToArray()) + ")" : ""));
            }

            // ---- les fautes connues
            var faultsPath = Path.Combine(folder, "fautes.tsv");
            List<BenchFault> faults = null;
            var hitBy = new Dictionary<BenchFault, List<Finding>>();
            if (File.Exists(faultsPath))
            {
                int unreadable;
                faults = ReadFaults(faultsPath, out unreadable);
                var outside = 0;
                var matching = 0;
                var families = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
                var categories = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
                var found = 0;
                var placed = 0;
                foreach (var fault in faults)
                {
                    var file = FileOf(files, fault.Version);
                    if (file == null || fault.Line < 1 || fault.Line > file.Lines.Count
                        || fault.Start < 0 || fault.End < fault.Start || fault.Start > file.Lines[fault.Line - 1].Length)
                    {
                        outside++;
                        continue;
                    }
                    placed++;
                    var text = file.Lines[fault.Line - 1];
                    if (Covers(text, fault)) matching++;
                    var hits = new List<Finding>();
                    foreach (var finding in file.Findings)
                        if (finding.ParagraphIndex == fault.Line - 1 && Hits(finding, fault)) hits.Add(finding);
                    hitBy[fault] = hits;
                    var family = FamilyLabel(fault.Family);
                    var category = CategoryLabel(fault.Category);
                    if (!families.ContainsKey(family)) families[family] = new int[2];
                    if (!categories.ContainsKey(category)) categories[category] = new int[2];
                    families[family][1]++;
                    categories[category][1]++;
                    if (hits.Count == 0) continue;
                    found++;
                    families[family][0]++;
                    categories[category][0]++;
                }
                numbers[name + "|fautes|relevées"] = found;
                numbers[name + "|fautes|connues"] = placed;
                output.WriteLine("   fautes relevées : " + found + " sur " + placed + Delta(before, name + "|fautes|relevées", found, ""));
                foreach (var family in families)
                {
                    numbers[name + "|fautes|famille:" + family.Key] = family.Value[0];
                    output.WriteLine("      " + family.Key.PadRight(12) + family.Value[0] + " sur " + family.Value[1]
                        + Delta(before, name + "|fautes|famille:" + family.Key, family.Value[0], ""));
                }
                var line = new StringBuilder("      par catégorie :");
                foreach (var category in categories)
                {
                    numbers[name + "|fautes|catégorie:" + category.Key] = category.Value[0];
                    line.Append(" " + category.Key + " " + category.Value[0] + "/" + category.Value[1]);
                }
                output.WriteLine(line.ToString());
                if (options.Diagnostic) Diagnose(files, faults, output);
                output.WriteLine("      fautes hors du texte : " + outside + " · lignes illisibles : " + unreadable
                    + " · positions confirmées par l'extrait : " + matching + " sur " + placed);
            }

            // ---- les alertes par règle et par niveau
            var known = chain.CheckerIds;
            var table = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
            for (var f = 0; f < files.Count; f++)
                foreach (var finding in files[f].Findings)
                {
                    var key = RuleLabel(finding.RuleId, known) + "|" + finding.Category + "|" + finding.Severity;
                    if (!table.ContainsKey(key)) table[key] = new int[files.Count];
                    table[key][f]++;
                }
            var header = new StringBuilder("   alertes par règle".PadRight(60));
            foreach (var file in files) header.Append(Short(SafeId(file.Name), 14).PadLeft(16));
            output.WriteLine(header.ToString());
            foreach (var row in table)
            {
                var parts = row.Key.Split('|');
                var text = new StringBuilder(("      " + Short(parts[0], 34)).PadRight(42) + (parts[1] + ", " + parts[2]).PadRight(18));
                for (var f = 0; f < files.Count; f++)
                {
                    var key = name + "|" + SafeId(files[f].Name) + "|règle:" + row.Key;
                    numbers[key] = row.Value[f];
                    text.Append((row.Value[f] + Delta(before, key, row.Value[f], "", true)).PadLeft(16));
                }
                output.WriteLine(text.ToString());
            }
            // Une règle qui ne dit plus rien : son écart se lit aussi.
            foreach (var entry in before)
            {
                if (entry.Value == 0 || numbers.ContainsKey(entry.Key)) continue;
                if (!entry.Key.StartsWith(name + "|", StringComparison.Ordinal) || entry.Key.IndexOf("|règle:", StringComparison.Ordinal) < 0) continue;
                var parts = entry.Key.Split('|');
                if (parts.Length < 5) continue;
                output.WriteLine("      " + Short(RuleLabel(parts[2].Substring("règle:".Length), known), 34).PadRight(36) + (SafeId(parts[3]) + ", " + SafeId(parts[4])).PadRight(18)
                    + " " + SafeId(parts[1]) + " : 0 (avant : " + entry.Value + ")");
            }

            WriteDetail(folder, files, faults, hitBy);
            if (!string.IsNullOrEmpty(options.Judge))
            {
                var drawn = WriteJudging(folder, files, options.Judge);
                output.WriteLine("   à juger : " + drawn + " alerte(s) de la règle " + RuleLabel(options.Judge, known) + " tirée(s) (fichier écrit à côté des textes)");
            }
            return true;
        }

        /// <summary>Une faute est relevée si une alerte tombe sur elle, à deux caractères près. Une
        /// alerte d'orthographe sur un nom propre (mot à majuscule) ne compte que pour une faute
        /// d'orthographe : le nom inconnu d'un personnage ne « trouve » pas l'accord fautif voisin.</summary>
        public static bool Hits(Finding finding, BenchFault fault)
        {
            return Hits(finding, fault, Tolerance, true);
        }

        public const int Tolerance = 2;

        /// <summary>L'écart entre l'alerte et la faute, en caractères : 0 si elles se touchent ou se recouvrent.</summary>
        public static bool Hits(Finding finding, BenchFault fault, int tolerance, bool properNounRule)
        {
            var gap = Math.Max(0, Math.Max(fault.Start - finding.End, finding.Start - fault.End));
            if (gap > tolerance) return false;
            if (properNounRule && finding.RuleId == "spelling" && !fault.Spelling && finding.Word.Length > 0 && char.IsUpper(finding.Word[0])) return false;
            return true;
        }

        /// <summary>Le nom d'une règle pour les comptes. Grammalecte ajoute à ses identifiants la
        /// place de l'action dans la règle (« __b2_a1_1 ») : une même règle se compte une fois.</summary>
        public static string RuleName(string ruleId)
        {
            if (string.IsNullOrEmpty(ruleId)) return "";
            var cut = ruleId.LastIndexOf("__b", StringComparison.Ordinal);
            if (cut <= 0) return ruleId;
            for (var i = cut + 3; i < ruleId.Length; i++)
            {
                var c = ruleId[i];
                if (!(char.IsDigit(c) || c == '_' || c == 'a')) return ruleId;
            }
            return ruleId.Substring(0, cut);
        }

        /// <summary>Le banc se contrôle lui-même, en nombres : les positions de fautes.tsv désignent-elles
        /// bien l'extrait fautif ? Un décalage constant dirait une convention mal lue.</summary>
        private static void Diagnose(List<TextFile> files, List<BenchFault> faults, TextWriter output)
        {
            int same = 0, inLine = 0, lineBefore = 0, lineAfter = 0, nowhere = 0, sameLength = 0, empty = 0, trimmed = 0, prefix = 0;
            var gaps = new SortedDictionary<int, int>();
            var lengthGaps = new SortedDictionary<int, int>();
            foreach (var fault in faults)
            {
                var file = FileOf(files, fault.Version);
                if (file == null || fault.Line < 1 || fault.Line > file.Lines.Count) continue;
                var text = file.Lines[fault.Line - 1];
                if (fault.Wrong.Length == 0) { empty++; continue; }
                var lengthGap = fault.Wrong.Length - (fault.End - fault.Start);
                if (lengthGap == 0) sameLength++;
                var bucket = Math.Max(-20, Math.Min(20, lengthGap));
                lengthGaps[bucket] = (lengthGaps.ContainsKey(bucket) ? lengthGaps[bucket] : 0) + 1;
                if (fault.Start >= 0 && fault.Start + fault.Wrong.Length <= text.Length
                    && string.CompareOrdinal(text, fault.Start, fault.Wrong, 0, fault.Wrong.Length) == 0) prefix++;
                var at = text.IndexOf(fault.Wrong, StringComparison.Ordinal);
                if (at < 0 && text.IndexOf(fault.Wrong.Trim(), StringComparison.Ordinal) >= 0) trimmed++;
                if (at >= 0)
                {
                    // L'occurrence la plus proche de la position annoncée.
                    var best = at;
                    for (var next = at; next >= 0; next = text.IndexOf(fault.Wrong, next + 1, StringComparison.Ordinal))
                        if (Math.Abs(next - fault.Start) < Math.Abs(best - fault.Start)) best = next;
                    inLine++;
                    if (best == fault.Start) same++;
                    var gap = Math.Max(-50, Math.Min(50, best - fault.Start));
                    gaps[gap] = (gaps.ContainsKey(gap) ? gaps[gap] : 0) + 1;
                }
                else if (fault.Line >= 2 && file.Lines[fault.Line - 2].IndexOf(fault.Wrong, StringComparison.Ordinal) >= 0) lineBefore++;
                else if (fault.Line < file.Lines.Count && file.Lines[fault.Line].IndexOf(fault.Wrong, StringComparison.Ordinal) >= 0) lineAfter++;
                else nowhere++;
            }
            var sensitivity = new StringBuilder("      diagnostic : fautes relevées selon la tolérance (caractères : avec la règle des noms propres / sans) :");
            for (var tolerance = 0; tolerance <= 6; tolerance++)
            {
                int with = 0, without = 0;
                foreach (var fault in faults)
                {
                    var file = FileOf(files, fault.Version);
                    if (file == null) continue;
                    bool a = false, b = false;
                    foreach (var finding in file.Findings)
                    {
                        if (finding.ParagraphIndex != fault.Line - 1) continue;
                        if (Hits(finding, fault, tolerance, true)) a = true;
                        if (Hits(finding, fault, tolerance, false)) b = true;
                    }
                    if (a) with++;
                    if (b) without++;
                }
                sensitivity.Append(" " + tolerance + " : " + with + " / " + without + " ;");
            }
            output.WriteLine(sensitivity.ToString());
            // Parmi les fautes que la règle des noms propres écarte : l'alerte était-elle en tête de phrase
            // (un mot à majuscule qui n'est pas forcément un nom) et tombait-elle sur la faute même ?
            int dropped = 0, atStart = 0, overlapping = 0;
            foreach (var fault in faults)
            {
                var file = FileOf(files, fault.Version);
                if (file == null || fault.Line < 1 || fault.Line > file.Lines.Count) continue;
                bool kept = false, start = false, over = false, any = false;
                foreach (var finding in file.Findings)
                {
                    if (finding.ParagraphIndex != fault.Line - 1) continue;
                    if (Hits(finding, fault, Tolerance, true)) kept = true;
                    else if (Hits(finding, fault, Tolerance, false))
                    {
                        any = true;
                        if (SentenceStart(file.Lines[fault.Line - 1], finding.Start)) start = true;
                        if (finding.Start < fault.End && fault.Start < finding.End) over = true;
                    }
                }
                if (kept || !any) continue;
                dropped++;
                if (start) atStart++;
                if (over) overlapping++;
            }
            output.WriteLine("      diagnostic : fautes écartées par la règle des noms propres : " + dropped + " (alerte en tête de phrase : " + atStart
                + ", alerte sur la faute même : " + overlapping + ")");
            output.WriteLine("      diagnostic : extrait dans la ligne " + inLine + " (au début annoncé " + same + ", en commençant au début annoncé " + prefix
                + "), ligne d'avant " + lineBefore + ", ligne d'après " + lineAfter + ", introuvable " + nowhere + " (dont retrouvé sans ses espaces " + trimmed
                + "), extrait vide " + empty + ", même longueur que fin - debut " + sameLength);
            var line = new StringBuilder("      diagnostic : écart entre la place trouvée et debut (écart × nombre) :");
            foreach (var gap in gaps) line.Append(" " + gap.Key + "×" + gap.Value);
            output.WriteLine(line.ToString());
            line = new StringBuilder("      diagnostic : longueur de l'extrait moins (fin - debut) :");
            foreach (var gap in lengthGaps) line.Append(" " + gap.Key + "×" + gap.Value);
            output.WriteLine(line.ToString());
            // Les signes autour des fautes qui ne sont pas d'orthographe (2.2.0, lot 3) : combien de fautes de
            // chaque catégorie touchent un guillemet, un tiret, deux-points… Des NOMBRES, par catégorie : de
            // quoi savoir quelle forme de faute une règle doit viser, sans lire une ligne du texte.
            var signs = new[] { '«', '»', '"', '\u201C', '\u201D', ':', ',', '.', '!', '?', '…', '—', '–', '-', '\'', '\u2019' };
            var names = new[] { "«", "»", "droit", "“", "”", "deux-points", "virgule", "point", "!", "?", "…", "cadratin", "demi", "trait", "apostrophe-droite", "apostrophe" };
            var byCategory = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
            foreach (var fault in faults)
            {
                if (fault.Spelling) continue;
                var file = FileOf(files, fault.Version);
                if (file == null || fault.Line < 1 || fault.Line > file.Lines.Count) continue;
                var text = file.Lines[fault.Line - 1];
                var category = CategoryLabel(fault.Category);
                int[] counts;
                if (!byCategory.TryGetValue(category, out counts)) byCategory[category] = counts = new int[signs.Length + 8];
                var from = Math.Max(0, fault.Start - 2);
                var to = Math.Min(text.Length, fault.End + 2);
                var any = false;
                for (var s = 0; s < signs.Length; s++)
                {
                    var found = false;
                    for (var i = from; i < to && !found; i++) found = text[i] == signs[s];
                    if (found) { counts[s]++; any = true; }
                }
                var extra = signs.Length;
                counts[extra]++;                                              // toutes
                if (!any) counts[extra + 1]++;                                // aucun signe
                if (fault.Start <= 3) counts[extra + 2]++;                    // en tête de paragraphe
                if (fault.End >= text.Length - 3) counts[extra + 3]++;        // en fin de paragraphe
                if (fault.End - fault.Start <= 2) counts[extra + 4]++;        // plage de deux caractères au plus
                var first = 0;
                while (first < text.Length && char.IsWhiteSpace(text[first])) first++;
                if (first < text.Length && (text[first] == '—' || text[first] == '–' || text[first] == '-')) counts[extra + 5]++; // paragraphe au tiret
                if (first < text.Length && (text[first] == '«' || text[first] == '\u201C')) counts[extra + 6]++;                 // paragraphe au guillemet
                if (text.IndexOf('«') >= 0 || text.IndexOf('»') >= 0) counts[extra + 7]++;                                       // paragraphe à guillemets
            }
            // Les MOTIFS autour d'un guillemet, pour les fautes qui ne sont pas d'orthographe : la suite des
            // signes (lettres réduites à « a » ou « A », blancs retirés) à trois signes près. Un motif n'est
            // fait que de ponctuation et de ces deux lettres : il ne dit rien du texte.
            var shapes = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var shapesHit = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var fault in faults)
            {
                if (fault.Spelling) continue;
                var file = FileOf(files, fault.Version);
                if (file == null || fault.Line < 1 || fault.Line > file.Lines.Count) continue;
                var text = file.Lines[fault.Line - 1];
                var shape = new StringBuilder(CategoryLabel(fault.Category) + " ");
                var from = Math.Max(0, fault.Start - 4);
                var to = Math.Min(text.Length, fault.End + 4);
                if (from == 0) shape.Append('^');
                var lastLetter = '\0';
                for (var i = from; i < to; i++)
                {
                    var c = text[i];
                    if (char.IsWhiteSpace(c) || c == '\u00A0' || c == '\u202F') { lastLetter = '\0'; continue; }
                    if (char.IsLetterOrDigit(c))
                    {
                        var letter = char.IsUpper(c) ? 'A' : 'a';
                        if (lastLetter == '\0') shape.Append(letter);
                        lastLetter = letter;
                        continue;
                    }
                    lastLetter = '\0';
                    shape.Append(c);
                }
                if (to == text.Length) shape.Append('$');
                var key = shape.ToString();
                if (key.IndexOf('«') < 0 && key.IndexOf('»') < 0 && CategoryLabel(fault.Category) != "g") continue;
                shapes[key] = (shapes.ContainsKey(key) ? shapes[key] : 0) + 1;
                foreach (var finding in file.Findings)
                    if (finding.ParagraphIndex == fault.Line - 1 && Hits(finding, fault))
                    {
                        shapesHit[key] = (shapesHit.ContainsKey(key) ? shapesHit[key] : 0) + 1;
                        break;
                    }
            }
            // Les signes de dialogue de chaque version, en nombres : ouvrants, fermants, paragraphes au tiret…
            foreach (var file in files)
            {
                int opens = 0, closes = 0, straight = 0, dashHeads = 0, quoteHeads = 0, closeEnds = 0, unbalanced = 0, closeIncise = 0, incises = 0;
                foreach (var text in file.Lines)
                {
                    int o = 0, c = 0;
                    for (var i = 0; i < text.Length; i++)
                    {
                        if (text[i] == '«') o++;
                        else if (text[i] == '»')
                        {
                            c++;
                            var next = i + 1;
                            while (next < text.Length && (text[next] == ' ' || text[next] == '\u00A0' || text[next] == '\u202F' || text[next] == ',')) next++;
                            if (next < text.Length && Incise.At(text, next) != null) closeIncise++;
                        }
                        else if (text[i] == '"') straight++;
                        else if ((text[i] == ',' || text[i] == '!' || text[i] == '?' || text[i] == '…') && Incise.At(text, i + 1) != null) incises++;
                    }
                    opens += o; closes += c;
                    if (o != c) unbalanced++;
                    var first = 0;
                    while (first < text.Length && char.IsWhiteSpace(text[first])) first++;
                    if (first < text.Length && (text[first] == '—' || text[first] == '–' || text[first] == '-')) dashHeads++;
                    if (first < text.Length && text[first] == '«') quoteHeads++;
                    var end = text.TrimEnd();
                    if (end.Length > 0 && end[end.Length - 1] == '»') closeEnds++;
                }
                output.WriteLine("      diagnostic : " + SafeId(file.Name) + " : « ×" + opens + ", » ×" + closes + ", guillemets droits ×" + straight + ", paragraphes au tiret ×" + dashHeads
                    + ", au guillemet ×" + quoteHeads + ", finis par » ×" + closeEnds + ", à guillemets non appariés ×" + unbalanced + ", » suivi d'une incise ×" + closeIncise
                    + ", incises après ponctuation ×" + incises);
            }
            line = new StringBuilder("      diagnostic : motifs de signes autour des fautes à guillemets (a = un mot, A = un mot à capitale) :");
            foreach (var shape in shapes) line.Append("  [" + shape.Key + "]×" + shape.Value + " dont relevées " + (shapesHit.ContainsKey(shape.Key) ? shapesHit[shape.Key] : 0));
            output.WriteLine(line.ToString());
            foreach (var pair in byCategory)
            {
                var extra = signs.Length;
                line = new StringBuilder("      diagnostic : catégorie " + pair.Key + ", " + pair.Value[extra] + " fautes ; signes à deux caractères près :");
                for (var s = 0; s < signs.Length; s++)
                    if (pair.Value[s] > 0) line.Append(" " + names[s] + "×" + pair.Value[s]);
                line.Append(" ; aucun signe×" + pair.Value[extra + 1] + " ; tête de paragraphe×" + pair.Value[extra + 2] + " ; fin de paragraphe×" + pair.Value[extra + 3]
                    + " ; plage ≤ 2×" + pair.Value[extra + 4] + " ; paragraphe au tiret×" + pair.Value[extra + 5] + ", au guillemet×" + pair.Value[extra + 6] + ", à guillemets×" + pair.Value[extra + 7]);
                output.WriteLine(line.ToString());
            }
        }

        /// <summary>L'extrait fautif de fautes.tsv est un bout de phrase AUTOUR de la faute : la position est
        /// bien lue si l'extrait se retrouve dans la ligne en recouvrant [debut, fin).</summary>
        private static bool Covers(string text, BenchFault fault)
        {
            if (fault.Wrong.Length == 0 || fault.End > text.Length) return false;
            for (var at = text.IndexOf(fault.Wrong, StringComparison.Ordinal); at >= 0; at = text.IndexOf(fault.Wrong, at + 1, StringComparison.Ordinal))
                if (at <= fault.Start && at + fault.Wrong.Length >= fault.End) return true;
            return false;
        }

        private static bool SentenceStart(string text, int at)
        {
            for (var i = Math.Min(at, text.Length) - 1; i >= 0; i--)
            {
                var c = text[i];
                if (char.IsWhiteSpace(c) || c == '«' || c == '"' || c == '“' || c == '—' || c == '–' || c == '-' || c == '\u00A0' || c == '\u202F') continue;
                return c == '.' || c == '!' || c == '?' || c == '…' || c == ':';
            }
            return true;
        }

        private static TextFile FileOf(List<TextFile> files, string version)
        {
            version = (version ?? "").Trim();
            foreach (var file in files)
            {
                var stem = Path.GetFileNameWithoutExtension(file.Name);
                if (stem.Equals(version, StringComparison.OrdinalIgnoreCase)
                    || stem.Equals("V" + version, StringComparison.OrdinalIgnoreCase)
                    || file.Name.Equals(version, StringComparison.OrdinalIgnoreCase)) return file;
            }
            // Un seul texte et pas de version : c'est lui.
            return files.Count == 1 && (version.Length == 0 || files[0].Name.Equals("texte.txt", StringComparison.OrdinalIgnoreCase)) ? files[0] : null;
        }

        // ------------------------------------------------------------------ lire

        /// <summary>Un paragraphe par ligne, UTF-8, fins de ligne Windows ou Unix ; la ligne vide
        /// reste un paragraphe (les numéros de ligne de fautes.tsv en dépendent).</summary>
        public static List<string> ReadLines(string path)
        {
            var text = File.ReadAllText(path, Encoding.UTF8);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            var lines = new List<string>(text.Split('\n'));
            for (var i = 0; i < lines.Count; i++)
                if (lines[i].EndsWith("\r", StringComparison.Ordinal)) lines[i] = lines[i].Substring(0, lines[i].Length - 1);
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            return lines;
        }

        /// <summary>fautes.tsv : id, version, ligne, debut, fin, famille, categorie, extrait_fautif,
        /// extrait_corrige — avec ou sans ligne d'en-tête. Une ligne illisible est comptée, pas lue.</summary>
        public static List<BenchFault> ReadFaults(string path, out int unreadable)
        {
            unreadable = 0;
            var faults = new List<BenchFault>();
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "id", 0 }, { "version", 1 }, { "ligne", 2 }, { "debut", 3 }, { "fin", 4 },
                { "famille", 5 }, { "categorie", 6 }, { "extrait_fautif", 7 }, { "extrait_corrige", 8 }
            };
            var first = true;
            foreach (var raw in ReadLines(path))
            {
                if (raw.Trim().Length == 0) continue;
                var cells = raw.Split('\t');
                if (first)
                {
                    first = false;
                    var named = false;
                    foreach (var cell in cells)
                        if (cell.Trim().Equals("ligne", StringComparison.OrdinalIgnoreCase)) named = true;
                    if (named)
                    {
                        for (var i = 0; i < cells.Length; i++) columns[cells[i].Trim()] = i;
                        continue;
                    }
                }
                int line, start, end;
                if (!int.TryParse(Cell(cells, columns, "ligne"), NumberStyles.Integer, CultureInfo.InvariantCulture, out line)
                    || !int.TryParse(Cell(cells, columns, "debut"), NumberStyles.Integer, CultureInfo.InvariantCulture, out start)
                    || !int.TryParse(Cell(cells, columns, "fin"), NumberStyles.Integer, CultureInfo.InvariantCulture, out end))
                {
                    unreadable++;
                    continue;
                }
                faults.Add(new BenchFault
                {
                    Id = Cell(cells, columns, "id"),
                    Version = Cell(cells, columns, "version"),
                    Line = line,
                    Start = start,
                    End = end,
                    Family = Cell(cells, columns, "famille"),
                    Category = Cell(cells, columns, "categorie"),
                    Wrong = RawCell(cells, columns, "extrait_fautif")
                });
            }
            return faults;
        }

        private static string RawCell(string[] cells, Dictionary<string, int> columns, string name)
        {
            int index;
            return columns.TryGetValue(name, out index) && index < cells.Length ? cells[index] : "";
        }

        private static string Cell(string[] cells, Dictionary<string, int> columns, string name)
        {
            return RawCell(cells, columns, name).Trim();
        }

        private static int CountWords(string line)
        {
            var count = 0;
            var inside = false;
            foreach (var c in line)
            {
                var letter = char.IsLetterOrDigit(c);
                if (letter && !inside) count++;
                inside = letter;
            }
            return count;
        }

        // ------------------------------------------------------------------ dire (des nombres)

        /// <summary>Ce qui a le droit de paraître en console : un identifiant — lettres, chiffres,
        /// quelques signes, sans espace, court. Tout le reste devient « (illisible) » : un nom de
        /// règle ne peut pas servir de passage à un morceau de texte.</summary>
        public static string SafeId(string value)
        {
            if (string.IsNullOrEmpty(value)) return "(vide)";
            if (value.Length > 80) return "(illisible)";
            foreach (var c in value)
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' || c == ':' || c == '#' || c == '+'))
                    return "(illisible)";
            return value;
        }

        /// <summary>Les règles maison, qui n'ont pas la forme de celles de Grammalecte. Une règle neuve s'y
        /// inscrit, ou porte un « _ » dans son nom.</summary>
        public static readonly HashSet<string> HomeRules = new HashSet<string>(StringComparer.Ordinal)
        {
            "spelling", Neologisms.Rule, Familiar.Rule, "repetition", DialogueChecker.Rule, StyleChecker.AdverbRule, StyleChecker.DullVerbRule,
            // Les dialogues (lot 3).
            DialogueProof.RuleOpen, DialogueProof.RuleStray, DialogueProof.RuleNested, DialogueProof.RuleLast,
            DialogueProof.RuleComma, DialogueProof.RuleColon, DialogueProof.RuleCapital, DialogueProof.RulePoint, DialogueProof.RuleEarly,
            // Les petits signes (lot 4).
            SmallSigns.RuleEuphonic, SmallSigns.RuleDoubled, SmallSigns.RuleHyphen, SmallSigns.RuleCestCe, SmallSigns.RuleYesNo, SmallSigns.RuleVocative, Glossary.Rule,
            // La grammaire en contexte (lot 8).
            "contexte-sujet-verbe", "contexte-sujet-inverse", "contexte-mode", "contexte-participe-que", "contexte-attribut", "contexte-sense-cense", "contexte-ou", "contexte-sujets-coordonnes", "contexte-groupe-nu", "contexte-futur-conditionnel", "contexte-subjonctif-imparfait", "contexte-imperatif", "contexte-courrait", "contexte-construction", "contexte-lequel", "contexte-pris", "contexte-cents"
        };

        /// <summary>Les règles de locution (lot 4) portent le nom de leur forme juste, lu dans le fichier
        /// LIVRÉ (dict/locutions-fr.tsv) : jamais un mot du texte.</summary>
        static Bench()
        {
            foreach (var entry in Locutions.Default.Entries) HomeRules.Add(entry.Id);
        }

        /// <summary>Le nom d'une règle tel que la console peut le montrer. Un identifiant bien formé ne
        /// suffit pas : un vérificateur fautif pourrait ranger là UN mot du texte. Passent les règles maison
        /// connues, les vérificateurs de la chaîne, et les noms à « _ » (la forme de Grammalecte, qu'aucun mot
        /// n'a). Le reste se compte sous « (illisible) » ; le détail écrit à côté des textes dit tout.</summary>
        public static string RuleLabel(string ruleId, ICollection<string> known)
        {
            var name = SafeId(RuleName(ruleId));
            if (name == "(vide)" || name == "(illisible)") return name;
            if (HomeRules.Contains(name) || (known != null && known.Contains(name)) || name.IndexOf('_') > 0) return name;
            return "(illisible)";
        }

        /// <summary>Une famille de fautes.tsv : l'une des trois du classement, sinon « (autre) ».</summary>
        public static string FamilyLabel(string family)
        {
            return family == "regle" || family == "grammaire" || family == "sens" ? family : "(autre)";
        }

        /// <summary>Un code de catégorie de fautes.tsv : une ou deux lettres, sinon « (autre) ».</summary>
        public static string CategoryLabel(string category)
        {
            if (string.IsNullOrEmpty(category) || category.Length > 2) return "(autre)";
            foreach (var c in category)
                if (!char.IsLetterOrDigit(c)) return "(autre)";
            return category;
        }

        private static string Short(string value, int length)
        {
            return value.Length <= length ? value : value.Substring(0, length - 1) + "…";
        }

        private static string Delta(Dictionary<string, int> before, string key, int now, string unit)
        {
            return Delta(before, key, now, unit, false);
        }

        private static string Delta(Dictionary<string, int> before, string key, int now, string unit, bool compact)
        {
            int was;
            if (before == null || !before.TryGetValue(key, out was))
                return before == null || before.Count == 0 || !compact ? "" : " (neuf)";
            var gap = now - was;
            if (compact) return gap == 0 ? "" : " (" + (gap > 0 ? "+" : "") + gap + ")";
            return " (avant : " + was + unit + ", écart " + (gap > 0 ? "+" : "") + gap + ")";
        }

        private static Dictionary<string, int> ReadNumbers(string path)
        {
            var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
            try
            {
                if (!File.Exists(path)) return numbers;
                foreach (var line in ReadLines(path))
                {
                    var tab = line.LastIndexOf('\t');
                    int value;
                    if (tab > 0 && int.TryParse(line.Substring(tab + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                        numbers[line.Substring(0, tab)] = value;
                }
            }
            catch { }
            return numbers;
        }

        private static void WriteNumbers(string path, SortedDictionary<string, int> numbers)
        {
            var text = new StringBuilder();
            foreach (var entry in numbers)
                text.Append(entry.Key).Append('\t').Append(entry.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        private static void AppendHistory(string path, SortedDictionary<string, int> numbers)
        {
            var line = new StringBuilder(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            foreach (var entry in numbers)
                if (entry.Key.IndexOf("|règle:", StringComparison.Ordinal) < 0 && entry.Key.IndexOf("|fautes|catégorie:", StringComparison.Ordinal) < 0)
                    line.Append('\t').Append(entry.Key).Append('=').Append(entry.Value.ToString(CultureInfo.InvariantCulture));
            File.AppendAllText(path, line.Append('\n').ToString(), new UTF8Encoding(false));
        }

        // ------------------------------------------------------------------ le détail, à côté des textes

        private static string Excerpt(string text, int start, int end)
        {
            start = Math.Max(0, Math.Min(start, text.Length));
            end = Math.Max(start, Math.Min(end, text.Length));
            var from = Math.Max(0, start - 50);
            var to = Math.Min(text.Length, end + 50);
            return (from > 0 ? "…" : "") + text.Substring(from, start - from) + "⟦" + text.Substring(start, end - start) + "⟧"
                + text.Substring(end, to - end) + (to < text.Length ? "…" : "");
        }

        private static string Flat(string value)
        {
            return (value ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        private static void WriteDetail(string folder, List<TextFile> files, List<BenchFault> faults,
            Dictionary<BenchFault, List<Finding>> hitBy)
        {
            var alerts = new StringBuilder("fichier\tligne\tdebut\tfin\tregle\tcategorie\tniveau\textrait\tmessage\tsuggestions\n");
            foreach (var file in files)
                foreach (var finding in file.Findings)
                {
                    var text = finding.ParagraphIndex >= 0 && finding.ParagraphIndex < file.Lines.Count ? file.Lines[finding.ParagraphIndex] : "";
                    alerts.Append(file.Name).Append('\t').Append(finding.ParagraphIndex + 1).Append('\t').Append(finding.Start).Append('\t')
                        .Append(finding.End).Append('\t').Append(Flat(finding.RuleId)).Append('\t').Append(finding.Category).Append('\t')
                        .Append(finding.Severity).Append('\t').Append(Flat(Excerpt(text, finding.Start, finding.End))).Append('\t')
                        .Append(Flat(finding.Message)).Append('\t').Append(Flat(string.Join(" | ", finding.Suggestions))).Append('\n');
                }
            File.WriteAllText(Path.Combine(folder, "banc-alertes.tsv"), alerts.ToString(), new UTF8Encoding(false));
            if (faults == null) return;
            var report = new StringBuilder("id\tversion\tligne\tfamille\tcategorie\trelevee\tregles\textrait_fautif\n");
            foreach (var fault in faults)
            {
                List<Finding> hits;
                var placed = hitBy.TryGetValue(fault, out hits);
                var rules = new List<string>();
                if (placed)
                    foreach (var hit in hits)
                        if (!rules.Contains(hit.RuleId)) rules.Add(hit.RuleId);
                report.Append(Flat(fault.Id)).Append('\t').Append(Flat(fault.Version)).Append('\t').Append(fault.Line).Append('\t')
                    .Append(Flat(fault.Family)).Append('\t').Append(Flat(fault.Category)).Append('\t')
                    .Append(!placed ? "hors du texte" : hits.Count > 0 ? "oui" : "non").Append('\t')
                    .Append(Flat(string.Join(" ", rules))).Append('\t').Append(Flat(fault.Wrong)).Append('\n');
            }
            File.WriteAllText(Path.Combine(folder, "banc-fautes.tsv"), report.ToString(), new UTF8Encoding(false));
        }

        /// <summary>Trente alertes d'une règle, tirées au hasard avec une graine fixe : le même tour
        /// redonne les mêmes. Un même passage présent dans plusieurs versions ne compte qu'une fois.</summary>
        private static int WriteJudging(string folder, List<TextFile> files, string rule)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var candidates = new List<string>();
            foreach (var file in files)
                foreach (var finding in file.Findings)
                {
                    if (finding.RuleId != rule && RuleName(finding.RuleId) != rule) continue;
                    if (finding.ParagraphIndex < 0 || finding.ParagraphIndex >= file.Lines.Count) continue;
                    var text = file.Lines[finding.ParagraphIndex];
                    if (!seen.Add(finding.Start + "|" + finding.Length + "|" + text)) continue;
                    candidates.Add("**" + file.Name + ", ligne " + (finding.ParagraphIndex + 1) + "** — " + Flat(finding.Message) + "\n\n> "
                        + Flat(Excerpt(text, finding.Start, finding.End))
                        + (finding.Suggestions.Count > 0 ? "\n\nProposé : " + Flat(string.Join(" | ", finding.Suggestions)) : "")
                        + "\n\nVerdict (juste / fausse alerte / discutable) : \n");
                }
            var random = new Random(JudgeSeed);
            for (var i = candidates.Count - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                var swap = candidates[i];
                candidates[i] = candidates[j];
                candidates[j] = swap;
            }
            var count = Math.Min(JudgeCount, candidates.Count);
            var page = new StringBuilder("# À juger : règle " + rule + "\n\n" + count + " alerte(s) sur " + candidates.Count
                + ", tirées au hasard (graine " + JudgeSeed + ").\n\n");
            for (var i = 0; i < count; i++) page.Append("## ").Append(i + 1).Append("\n\n").Append(candidates[i]).Append('\n');
            var safe = new StringBuilder();
            foreach (var c in rule) safe.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            File.WriteAllText(Path.Combine(folder, "banc-a-juger-" + safe + ".md"), page.ToString(), new UTF8Encoding(false));
            return count;
        }
    }
}
