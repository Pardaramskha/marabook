using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Marabook.Model;

namespace Marabook.Correction
{
    /// <summary>Le pilote de correction : exécute les vérificateurs actifs,
    /// agrège, trie par position, et filtre — plages NoProof, mots ignorés
    /// dans le projet (persistés au .plot), mots ignorés partout (réglages),
    /// signalements ignorés « ici » (session seulement : une position exacte
    /// ne survit pas honnêtement aux éditions, tranché et documenté).
    /// Aucune dépendance WPF.</summary>
    public class CheckerHost
    {
        private readonly List<IChecker> _checkers = new List<IChecker>();

        /// <summary>« Ignorer dans ce projet » — brancher Project.ProofIgnored
        /// (la liste vit et se persiste avec le projet).</summary>
        public List<string> ProjectIgnored = new List<string>();

        /// <summary>« Ignorer partout » — brancher AppSettings.ProofIgnored.</summary>
        public List<string> GlobalIgnored = new List<string>();

        /// <summary>« Ignorer cette règle » (batch 29) — des RuleId (les
        /// sRuleId de Grammalecte), filtrés APRÈS cache comme les mots
        /// ignorés. Brancher Project.IgnoredRules (persisté au .plot v10).</summary>
        public List<string> IgnoredRules = new List<string>();

        /// <summary>« Ignorer partout » dans L'ÉCRIT ouvert (1.1.0, 30/10) :
        /// des mots, et des règles préfixées RulePrefix — brancher
        /// BinderItem.ProofIgnored (persisté au .plot v44). Jamais le projet.</summary>
        public List<string> ItemIgnored = new List<string>();
        public const string RulePrefix = "règle:";

        // « Ignorer ici » : clé règle|paragraphe|début|mot, pour la session ; ce qui
        // dure d'une session à l'autre est dans ItemHere (ProofSpot).
        private readonly HashSet<string> _here = new HashSet<string>();

        /// <summary>Le PROFIL DE CORRECTION en vigueur (2.2.0, lot 1), ou null (tout passe, comme avant). Il
        /// filtre APRÈS le cache, comme les ignorés : changer de norme ou de niveau ne relance aucune
        /// vérification. Il pose aussi le niveau de chaque signalement. Il ne touche JAMAIS aux listes de
        /// l'auteur (règles tues, mots ignorés) : une famille coupée puis rallumée les retrouve intactes.</summary>
        public ProofProfile Profile;

        /// <summary>L'écrit ouvert (2.2.0) : les « Ignorer ici » de la session portent son nom dans leur clé.
        /// Avant, la clé ne disait que règle, paragraphe et place : un signalement tu dans un écrit taisait
        /// celui de même place dans un autre — et dans un autre projet.</summary>
        public object Owner;

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, string> _ownerIds
            = new System.Runtime.CompilerServices.ConditionalWeakTable<object, string>();
        private int _ownerCount;

        private string OwnerId(object owner)
        {
            if (owner == null) return "";
            string id;
            if (!_ownerIds.TryGetValue(owner, out id))
            {
                id = (++_ownerCount).ToString(System.Globalization.CultureInfo.InvariantCulture);
                _ownerIds.Add(owner, id);
            }
            return id;
        }

        public List<IChecker> Checkers { get { return _checkers; } }

        public void Add(IChecker checker)
        {
            // Un différé est forcément local au paragraphe : c'est le cache
            // d'empreinte qui arbitre la péremption de ses réponses.
            if (checker is IDeferredChecker
                && checker.Scope != CheckerScope.ParagraphLocal)
                throw new InvalidOperationException(
                    "Un vérificateur différé doit être ParagraphLocal.");
            _checkers.Add(checker);
        }

        // Cache des vérificateurs LOCAUX (batch 27, lot B ; re-clé batch 30) :
        // par (vérificateur, EMPREINTE du texte plat), les signalements
        // produits — un paragraphe inchangé n'est jamais revérifié. La clé
        // par CONTENU (et non par index) fait survivre le cache au
        // déplacement d'un paragraphe ET au changement d'écrit : revenir sur
        // un chapitre déjà vu ne revérifie rien. Les vérificateurs globaux
        // (répétitions) repassent entiers à chaque cycle, par nature.
        private readonly Dictionary<string, List<Finding>> _cache
            = new Dictionary<string, List<Finding>>();
        private int _cachedParagraphCount;

        // Soupape : le cache par contenu ne périme jamais de lui-même (chaque
        // frappe crée une entrée, l'ancienne reste). Bien au-delà de tout
        // projet réel — au plafond, on repart de zéro, simplement.
        private const int CacheCap = 50000;

        // ---- le versant DIFFÉRÉ (batch 29, lot A) --------------------------
        // Les continuations arrivent sur un thread du pool pendant que le fil
        // UI relance Run() : toutes les structures partagées passent sous un
        // même verrou, à grain grossier — chaque section est minuscule.
        private readonly object _gate = new object();
        // Demandes en vol, clé « vérificateur|paragraphe|empreinte » : une
        // même demande n'est jamais relancée tant qu'elle court.
        private readonly HashSet<string> _pending = new HashSet<string>();
        // La DERNIÈRE empreinte demandée par (vérificateur|paragraphe) :
        // c'est elle qui décide de jeter une réponse périmée — si le
        // paragraphe a changé depuis la demande, l'empreinte au retour ne
        // correspond plus, la réponse est ignorée.
        private readonly Dictionary<string, long> _latestRequest
            = new Dictionary<string, long>();
        // La génération de connaissance : InvalidateCache et CancelDeferred
        // l'incrémentent — une réponse partie sous l'ancienne génération est
        // jetée MÊME si le texte n'a pas bougé (elle a été calculée avec une
        // connaissance ou des options périmées), et la demande se relance.
        private int _generation;
        private CancellationTokenSource _cancel = new CancellationTokenSource();

        /// <summary>Des résultats différés viennent d'être admis au cache —
        /// l'interface relance Run() (peu coûteux : tout est en cache) et
        /// repeint. LEVÉ SUR UN THREAD DU POOL : au consommateur WPF de
        /// passer par son Dispatcher, une fois par lot, jamais par
        /// signalement (le pilote reste sans WPF, testable console).</summary>
        public event Action DeferredArrived;

        /// <summary>Nombre de demandes différées en vol — l'état « analyse
        /// en cours » du panneau Correction (lot D).</summary>
        public int PendingDeferred
        {
            get { lock (_gate) return _pending.Count; }
        }

        /// <summary>Annule tout le différé en vol : changement d'écrit,
        /// fermeture du projet, sortie de l'application. N'attend rien — les
        /// tâches encore en route verront leur réponse jetée (leur clé de
        /// demande a disparu).</summary>
        public void CancelDeferred()
        {
            CancellationTokenSource retired;
            lock (_gate)
            {
                retired = _cancel;
                _cancel = new CancellationTokenSource();
                _pending.Clear();
                _latestRequest.Clear();
                _generation++;
            }
            retired.Cancel();
        }

        /// <summary>Tous les signalements du document, triés par position,
        /// filtrés (NoProof, ignorés). C'est LA sortie du pilote.</summary>
        public List<Finding> Run(TextDocument document, StyleSheet styles)
        {
            var findings = new List<Finding>();
            foreach (var checker in _checkers)
                if (checker.Scope == CheckerScope.WholeDocument)
                    findings.AddRange(checker.Check(document, styles));
                else
                    findings.AddRange(RunLocal(checker, document, styles));
            var kept = new List<Finding>();
            foreach (var finding in findings)
            {
                if (IsFiltered(document, finding)) continue;
                if (Profile != null)
                {
                    var level = Profile.LevelOf(finding);
                    if (level == ProofLevel.None) continue;
                    finding.Level = level;
                }
                kept.Add(finding);
            }
            DropDoubles(kept);
            // Tri TOTAL (batch 27, lot 0.4) : List.Sort est un introsort
            // INSTABLE — deux signalements au même (paragraphe, offset), cas
            // normal en typographie, s'ordonnaient arbitrairement. Le
            // départage descend jusqu'à la longueur pour que deux passes
            // rendent toujours le même ordre.
            kept.Sort(delegate(Finding a, Finding b)
            {
                if (a.ParagraphIndex != b.ParagraphIndex)
                    return a.ParagraphIndex.CompareTo(b.ParagraphIndex);
                if (a.Start != b.Start) return a.Start.CompareTo(b.Start);
                var checker = string.CompareOrdinal(a.CheckerId, b.CheckerId);
                if (checker != 0) return checker;
                var rule = string.CompareOrdinal(a.RuleId, b.RuleId);
                if (rule != 0) return rule;
                return a.Length.CompareTo(b.Length);
            });
            return kept;
        }

        /// <summary>UNE FAUTE, UNE ALERTE (2.2.0, lot 4). Quand une règle de Marabook à correction exacte
        /// (locution, petit signe, dialogue) et une autre alerte — Grammalecte, l'orthographe — tombent sur le
        /// même passage, celle de Marabook l'emporte : elle nomme la faute et porte sa correction. Décidé ici,
        /// après les filtres : une règle de Marabook que l'auteur a tue laisse parler l'autre.</summary>
        internal static void DropDoubles(List<Finding> findings)
        {
            var home = new List<Finding>();
            foreach (var finding in findings)
                if (IsHomeExact(finding)) home.Add(finding);
            if (home.Count == 0) return;
            findings.RemoveAll(delegate(Finding other)
            {
                if (IsHomeExact(other)) return false;
                if (other.CheckerId != "grammar" && other.CheckerId != "spelling") return false;
                foreach (var mine in home)
                    if (mine.ParagraphIndex == other.ParagraphIndex && other.Start < mine.End && mine.Start < other.End) return true;
                return false;
            });
        }

        private static bool IsHomeExact(Finding finding)
        {
            var rule = finding.RuleId ?? "";
            return rule.StartsWith("locution-", StringComparison.Ordinal) || rule.StartsWith("signe-", StringComparison.Ordinal)
                || rule.StartsWith("dialogue-", StringComparison.Ordinal) || rule == Glossary.Rule;
        }

        /// <summary>La passe d'un vérificateur LOCAL sous cache : seuls les
        /// paragraphes dont l'empreinte a changé sont revérifiés ; les
        /// signalements mis en cache portent des offsets locaux, leur
        /// ParagraphIndex est (re)posé ici — un paragraphe qui se déplace
        /// dans le document garde son cache tant que son texte est le même
        /// à l'index près.</summary>
        private List<Finding> RunLocal(IChecker checker, TextDocument document,
            StyleSheet styles)
        {
            lock (_gate)
            {
                // Le document a rétréci : les demandes différées au-delà
                // meurent (leur clé de position n'a plus de sens). Le cache,
                // lui, est par contenu — rien à faire, la soupape veille.
                if (document.Paragraphs.Count < _cachedParagraphCount)
                {
                    var stale = new List<string>();
                    foreach (var key in _latestRequest.Keys)
                    {
                        var separator = key.LastIndexOf('|');
                        int index;
                        if (int.TryParse(key.Substring(separator + 1), out index)
                            && index >= document.Paragraphs.Count)
                            stale.Add(key);
                    }
                    foreach (var key in stale) _latestRequest.Remove(key);
                }
                _cachedParagraphCount = document.Paragraphs.Count;
            }

            var deferred = checker as IDeferredChecker;
            var results = new List<Finding>();
            for (var p = 0; p < document.Paragraphs.Count; p++)
            {
                var paragraph = document.Paragraphs[p];
                var fingerprint = FingerprintOf(paragraph);
                var key = checker.Id + "|" + fingerprint;
                List<Finding> entry;
                bool hit;
                lock (_gate)
                    hit = _cache.TryGetValue(key, out entry);
                if (!hit)
                {
                    if (deferred != null)
                    {
                        // JAMAIS d'attente : la demande part, la passe
                        // courante se rend sans elle, la réponse fusionnera
                        // au cycle que DeferredArrived déclenchera.
                        RequestDeferred(deferred, paragraph, p, fingerprint,
                            styles);
                        continue;
                    }
                    entry = checker.CheckParagraph(paragraph, styles)
                        ?? new List<Finding>();
                    lock (_gate) StoreEntry(key, entry);
                }
                // Copies : l'entrée est partagée par tous les paragraphes de
                // même contenu (voir Finding.CloneForParagraph).
                foreach (var finding in entry)
                    results.Add(finding.CloneForParagraph(p));
            }
            return results;
        }

        /// <summary>Dépose une entrée au cache par contenu, soupape comprise.
        /// À appeler SOUS _gate.</summary>
        private void StoreEntry(string key, List<Finding> findings)
        {
            if (_cache.Count >= CacheCap) _cache.Clear();
            _cache[key] = findings;
        }

        /// <summary>Préchauffe le cache d'UN paragraphe pour tous les
        /// vérificateurs locaux SYNCHRONES (batch 30) — la pompe de
        /// l'ouverture avance paragraphe par paragraphe, à priorité oisive,
        /// pour que le premier clic sur un chapitre trouve tout prêt. Les
        /// différés (grammaire) ne sont PAS sollicités : pas de rafale
        /// Grammalecte à l'ouverture. Rend les signalements FRAIS (calculés
        /// ici même) : c'est la matière du préchauffage des suggestions ;
        /// un paragraphe déjà en cache rend une liste vide.</summary>
        public List<Finding> WarmParagraph(TextDocument document, int index,
            StyleSheet styles)
        {
            var fresh = new List<Finding>();
            if (index < 0 || index >= document.Paragraphs.Count) return fresh;
            var paragraph = document.Paragraphs[index];
            var fingerprint = FingerprintOf(paragraph);
            foreach (var checker in _checkers)
            {
                if (checker.Scope != CheckerScope.ParagraphLocal) continue;
                if (checker is IDeferredChecker) continue;
                var key = checker.Id + "|" + fingerprint;
                bool hit;
                lock (_gate) hit = _cache.ContainsKey(key);
                if (hit) continue;
                var findings = checker.CheckParagraph(paragraph, styles)
                    ?? new List<Finding>();
                lock (_gate) StoreEntry(key, findings);
                fresh.AddRange(findings);
            }
            return fresh;
        }

        /// <summary>Lance une vérification différée d'UN paragraphe. Déduplication
        /// par (vérificateur, paragraphe, empreinte, génération) ; à l'arrivée,
        /// la réponse n'est admise au cache que si elle est encore la DERNIÈRE
        /// demandée (empreinte) ET de la génération courante — sinon elle est
        /// jetée en silence, comme l'est une tâche annulée ou en faute.</summary>
        private void RequestDeferred(IDeferredChecker checker,
            TextParagraph paragraph, int index, long fingerprint,
            StyleSheet styles)
        {
            var key = checker.Id + "|" + index;
            int generation;
            CancellationToken token;
            lock (_gate)
            {
                generation = _generation;
                var pendingKey = key + "|" + fingerprint + "|" + generation;
                if (!_pending.Add(pendingKey)) return; // déjà en vol
                _latestRequest[key] = fingerprint;
                token = _cancel.Token;
            }
            var flight = key + "|" + fingerprint + "|" + generation;
            Task<List<Finding>> task = null;
            try
            {
                task = checker.CheckParagraphAsync(paragraph, styles, token);
            }
            catch { }
            if (task == null)
            {
                // Le vérificateur a levé avant même de rendre sa tâche : il
                // se tait, la demande pourra repartir au prochain cycle.
                lock (_gate) _pending.Remove(flight);
                return;
            }
            task.ContinueWith(delegate(Task<List<Finding>> done)
            {
                var admitted = false;
                lock (_gate)
                {
                    _pending.Remove(flight);
                    long latest;
                    if (done.Status == TaskStatus.RanToCompletion
                        && done.Result != null
                        && generation == _generation
                        && _latestRequest.TryGetValue(key, out latest)
                        && latest == fingerprint)
                    {
                        // Admis au cache PAR CONTENU (batch 30) : la clé de
                        // position ne servait qu'à la péremption, ci-dessus.
                        StoreEntry(checker.Id + "|" + fingerprint, done.Result);
                        admitted = true;
                    }
                }
                // Observer l'exception d'une tâche en faute (sinon le
                // finaliseur de Task la relève) — le vérificateur se tait.
                var ignored = done.Exception;
                if (admitted)
                {
                    var handler = DeferredArrived;
                    if (handler != null) handler();
                }
            }, TaskContinuationOptions.ExecuteSynchronously);
        }

        /// <summary>FNV-1a du texte plat (+ nombre de runs). NoProof ne
        /// change pas l'empreinte À DESSEIN : le filtrage NoProof relit le
        /// document VIVANT après cache, jamais les signalements gelés.</summary>
        private static long FingerprintOf(TextParagraph paragraph)
        {
            var text = PivotEdit.FlatText(paragraph);
            unchecked
            {
                var hash = (long)1469598103934665603;
                foreach (var c in text)
                {
                    hash ^= c;
                    hash *= 1099511628211;
                }
                hash ^= paragraph.Runs.Count * 397;
                return hash;
            }
        }

        /// <summary>Vide le cache des vérificateurs locaux — OBLIGATOIRE
        /// quand leur CONNAISSANCE change sans que le texte change (mot
        /// enseigné au dictionnaire personnel) : l'empreinte du paragraphe
        /// est la même, le verdict ne l'est plus. Les ignorés, eux, sont
        /// filtrés APRÈS cache et ne demandent rien.</summary>
        public void InvalidateCache()
        {
            lock (_gate)
            {
                _cache.Clear();
                // Le différé en vol a été calculé avec la connaissance (ou
                // les options) d'avant : sa réponse est désormais périmée
                // même à texte inchangé — changement de génération, et les
                // demandes repartent au prochain cycle.
                _pending.Clear();
                _latestRequest.Clear();
                _generation++;
            }
        }

        /// <summary>« Ignorer ici » : ce signalement précis, cette session.
        /// Un déplacement du texte AVANT la plage change les offsets et fait
        /// réapparaître le signalement — limite assumée, testée en C5.</summary>
        public void IgnoreHere(Finding finding)
        {
            IgnoreHere(finding, null, null);
        }

        /// <summary>Le même, en retenant DE QUI et DE QUOI il s'agit (01/12/2026,
        /// Rémi : la « Liste des ignorés ») : l'écrit où le signalement a été
        /// tu et le passage visé — de quoi le montrer et le réactiver.</summary>
        public void IgnoreHere(Finding finding, object owner, string excerpt)
        {
            var key = HereKey(finding, owner ?? Owner);
            _here.Add(key);
            _hereInfo[key] = new IgnoredHere { Finding = finding, Owner = owner, Excerpt = excerpt ?? "" };
        }

        /// <summary>Un « Ignorer ici » de la session.</summary>
        public sealed class IgnoredHere
        {
            public Finding Finding;
            public object Owner;
            public string Excerpt = "";
        }

        private readonly Dictionary<string, IgnoredHere> _hereInfo = new Dictionary<string, IgnoredHere>();

        /// <summary>Les « Ignorer ici » posés dans cet écrit pendant la session, dans l'ordre du texte.</summary>
        public List<IgnoredHere> HereOf(object owner)
        {
            var list = new List<IgnoredHere>();
            foreach (var entry in _hereInfo.Values)
                if (ReferenceEquals(entry.Owner, owner)) list.Add(entry);
            list.Sort(delegate(IgnoredHere a, IgnoredHere b)
            {
                var byParagraph = a.Finding.ParagraphIndex.CompareTo(b.Finding.ParagraphIndex);
                return byParagraph != 0 ? byParagraph : a.Finding.Start.CompareTo(b.Finding.Start);
            });
            return list;
        }

        /// <summary>Les « Ignorer ici » ENREGISTRÉS de l'écrit ouvert (01/12/2026, Rémi) — brancher
        /// BinderItem.ProofHere. Ancrés au texte de leur paragraphe : voir ProofSpot.</summary>
        public List<ProofSpot> ItemHere = new List<ProofSpot>();

        /// <summary>« Ignorer ici », enregistré : la session le tait aussitôt (clé de position), et le
        /// point entre dans ItemHere, ancré au texte du paragraphe, pour la prochaine ouverture.</summary>
        public ProofSpot IgnoreHere(Finding finding, object owner, string excerpt, string paragraphText)
        {
            IgnoreHere(finding, owner, excerpt);
            if (paragraphText == null) return null;
            var spot = new ProofSpot
            {
                Rule = finding.RuleId ?? "",
                Word = finding.Word ?? "",
                Start = finding.Start,
                Anchor = ProofSpot.AnchorOf(paragraphText),
                Excerpt = excerpt ?? "",
                Message = finding.Message ?? "",
                SessionKey = HereKey(finding, owner ?? Owner)
            };
            foreach (var known in ItemHere)
                if (known.Same(spot)) { known.SessionKey = spot.SessionKey; return known; }
            ItemHere.Add(spot);
            return spot;
        }

        /// <summary>Réactive un point enregistré (la « Liste des ignorés »).</summary>
        public void UnignoreSpot(ProofSpot spot)
        {
            if (spot == null) return;
            ItemHere.RemoveAll(delegate(ProofSpot known) { return ReferenceEquals(known, spot) || known.Same(spot); });
            if (spot.SessionKey != null)
            {
                _here.Remove(spot.SessionKey);
                _hereInfo.Remove(spot.SessionKey);
            }
        }

        private bool MatchesSpot(TextDocument document, Finding finding)
        {
            if (ItemHere.Count == 0 || document == null) return false;
            string anchor = null;
            foreach (var spot in ItemHere)
            {
                if (spot.Start != finding.Start || spot.Rule != finding.RuleId || spot.Word != finding.Word) continue;
                if (anchor == null)
                {
                    if (finding.ParagraphIndex < 0 || finding.ParagraphIndex >= document.Paragraphs.Count) return false;
                    anchor = ProofSpot.AnchorOf(PivotEdit.FlatText(document.Paragraphs[finding.ParagraphIndex]));
                }
                if (spot.Anchor == anchor) return true;
            }
            return false;
        }

        // — Les « ignorer » SE DÉFONT (30/11, Rémi) : un Ctrl+Z les retire.
        public void UnignoreHere(Finding finding)
        {
            var key = HereKey(finding, Owner);
            // Tu au nom d'un écrit que le pilote ne connaît pas (ou plus) : la clé se retrouve par sa place.
            if (!_here.Contains(key))
            {
                var plain = PlainKey(finding);
                foreach (var known in _here)
                    if (known.EndsWith(plain, StringComparison.Ordinal)) { key = known; break; }
            }
            _here.Remove(key);
            _hereInfo.Remove(key);
            ItemHere.RemoveAll(delegate(ProofSpot spot) { return spot.SessionKey == key; });
        }

        /// <summary>« Ignorer partout » (tous les projets) se défait aussi.</summary>
        public void UnignoreEverywhere(string word)
        {
            RemoveWord(GlobalIgnored, word);
        }

        public void UnignoreInProject(string word)
        {
            RemoveWord(ProjectIgnored, word);
        }

        public void UnignoreInItem(string key)
        {
            if (key == null) return;
            if (key.StartsWith(RulePrefix, StringComparison.Ordinal)) ItemIgnored.Remove(key);
            else RemoveWord(ItemIgnored, key);
        }

        public void UnignoreRule(string ruleId)
        {
            if (!string.IsNullOrEmpty(ruleId)) IgnoredRules.Remove(ruleId);
        }

        private static void RemoveWord(List<string> list, string word)
        {
            for (var i = list.Count - 1; i >= 0; i--)
                if (string.Equals(list[i], word, StringComparison.OrdinalIgnoreCase)) list.RemoveAt(i);
        }

        /// <summary>« Ignorer dans ce projet » : le mot, insensible à la
        /// casse, pour tous les vérificateurs.</summary>
        public void IgnoreInProject(string word)
        {
            if (!ContainsWord(ProjectIgnored, word)) ProjectIgnored.Add(word);
        }

        public void IgnoreEverywhere(string word)
        {
            if (!ContainsWord(GlobalIgnored, word)) GlobalIgnored.Add(word);
        }

        /// <summary>« Ignorer partout » dans l'écrit ouvert : le mot du
        /// signalement s'il en a un (orthographe, répétition, néologisme…),
        /// sinon sa règle (grammaire, typographie) — dans ItemIgnored, donc
        /// dans ce document seul. Rend la clé inscrite, ou null.</summary>
        public string IgnoreInItem(Finding finding)
        {
            var key = ItemKey(finding);
            if (key == null) return null;
            if (key.StartsWith(RulePrefix, StringComparison.Ordinal))
            {
                if (!ItemIgnored.Contains(key)) ItemIgnored.Add(key);
            }
            else if (!ContainsWord(ItemIgnored, key)) ItemIgnored.Add(key);
            return key;
        }

        /// <summary>La clé d'un signalement dans la liste de l'écrit : son mot,
        /// sinon « règle:id », sinon rien.</summary>
        public static string ItemKey(Finding finding)
        {
            if (finding.Word.Length > 0) return finding.Word;
            if (finding.RuleId.Length > 0) return RulePrefix + finding.RuleId;
            return null;
        }

        private bool IsFiltered(TextDocument document, Finding finding)
        {
            if (_here.Count > 0)
            {
                if (_here.Contains(HereKey(finding, Owner))) return true;
                // Sans écrit déclaré (pilote nu : tests, outils), la place seule fait foi, comme avant la 2.2.
                if (Owner == null)
                {
                    var plain = PlainKey(finding);
                    foreach (var known in _here)
                        if (known.EndsWith(plain, StringComparison.Ordinal)) return true;
                }
            }
            if (MatchesSpot(document, finding)) return true;
            if (finding.Word.Length > 0
                && (ContainsWord(ProjectIgnored, finding.Word)
                    || ContainsWord(GlobalIgnored, finding.Word)
                    || ContainsWord(ItemIgnored, finding.Word))) return true;
            if (finding.RuleId.Length > 0
                && (IgnoredRules.Contains(finding.RuleId)
                    || ItemIgnored.Contains(RulePrefix + finding.RuleId))) return true;
            return OverlapsNoProof(document, finding);
        }

        /// <summary>« Ignorer cette règle » : plus aucun signalement portant
        /// ce RuleId — filtré après cache, aucune invalidation nécessaire.</summary>
        public void IgnoreRule(string ruleId)
        {
            if (!string.IsNullOrEmpty(ruleId) && !IgnoredRules.Contains(ruleId))
                IgnoredRules.Add(ruleId);
        }

        /// <summary>Vrai si la plage du signalement touche un run marqué
        /// « ne pas corriger » — mêmes unités plates que PivotEdit.</summary>
        private static bool OverlapsNoProof(TextDocument document, Finding finding)
        {
            if (finding.ParagraphIndex < 0
                || finding.ParagraphIndex >= document.Paragraphs.Count) return false;
            var cursor = 0;
            foreach (var run in document.Paragraphs[finding.ParagraphIndex].Runs)
            {
                var length = PivotEdit.IsElement(run) ? 1 : run.Text.Length;
                if (run.NoProof && cursor < finding.End && finding.Start < cursor + length)
                    return true;
                cursor += length;
            }
            return false;
        }

        private string HereKey(Finding finding, object owner)
        {
            return OwnerId(owner) + PlainKey(finding);
        }

        private static string PlainKey(Finding finding)
        {
            return "|" + finding.RuleId + "|" + finding.ParagraphIndex + "|"
                + finding.Start + "|" + finding.Word;
        }

        /// <summary>0.3 (batch 27) : la clé d'ignoré est LA MÊME normalisation
        /// que celle des vérificateurs — FrenchTokenizer.Fold (casse ET
        /// accents pliés). « Ignorer » COEUR fait taire cœur, Cœur et coeur ;
        /// OrdinalIgnoreCase ne pliait que la casse.</summary>
        private static bool ContainsWord(List<string> list, string word)
        {
            var key = FrenchTokenizer.Fold(word);
            foreach (var entry in list)
                if (FrenchTokenizer.Fold(entry) == key)
                    return true;
            return false;
        }
    }
}
