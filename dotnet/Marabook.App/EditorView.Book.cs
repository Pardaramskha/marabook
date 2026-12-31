using System;
using System.Collections.Generic;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>La chaîne de correction de L'ANALYSE DU LIVRE (2.2.0, lot 5) : les mêmes réglages que
    /// l'éditeur, mais ses propres vérificateurs et son propre pont Grammalecte — elle tourne hors du fil
    /// de l'interface et ne partage rien de modifiable avec la frappe.</summary>
    public partial class EditorView
    {
        private Correction.Grammalecte.GrammalecteBridge _bookBridge;

        /// <summary>À appeler sur le fil de l'interface : tout ce qui se lit dans les réglages et le projet
        /// est COPIÉ ici. La chaîne rendue ne sert ensuite que sur le fil de l'analyse.</summary>
        internal CheckerHost BuildBookHost()
        {
            var profile = Settings.AppSettings.EffectiveCorrection;
            var host = new CheckerHost { Profile = profile.Clone() };
            host.ProjectIgnored = _project != null ? new List<string>(_project.ProofIgnored) : new List<string>();
            host.IgnoredRules = _project != null ? new List<string>(_project.IgnoredRules) : new List<string>();
            host.GlobalIgnored = new List<string>(Settings.AppSettings.ProofIgnored);
            if (Settings.AppSettings.StyleEnabled && Settings.AppSettings.StyleRepetitions)
            {
                // Sur le fil de l'analyse, les noms sont une COPIE prise ici.
                var repetitions = new RepetitionChecker { Lemma = _lemma };
                ConfigureRepetitions(repetitions, ProjectNames());
                host.Add(repetitions);
            }
            if (Settings.AppSettings.StyleEnabled && Settings.AppSettings.StyleDialogue)
                host.Add(new DialogueChecker { Lemma = _lemma });
            if (profile.DialogueOn)
            {
                var typography = Settings.AppSettings.Typography;
                host.Add(new DialogueProofChecker { Norm = profile.Quote, Typography = delegate { return typography; } });
            }
            if (profile.LocutionsOn)
            {
                var bookNames = ProjectNames();
                host.Add(new LocutionChecker { Names = delegate { return bookNames; } });
            }
            if (profile.CoherenceOn && _project != null && _project.Glossary.Count > 0)
            {
                var glossary = new List<GlossaryEntry>(_project.Glossary);
                host.Add(new GlossaryChecker { Entries = delegate { return glossary; } });
            }
            var projectWords = _project != null ? new List<LexiconEntry>(_project.Lexicon) : new List<LexiconEntry>();
            var globalWords = new List<LexiconEntry>(Settings.AppSettings.Lexicon);
            if (_spellEngine != null)
            {
                var spell = new SpellChecker(_spellEngine) { ProjectWords = projectWords, GlobalWords = globalWords, Neologisms = Settings.AppSettings.NeologismsEnabled };
                if (Settings.AppSettings.SpellEnabled) host.Add(spell);
                if (Settings.AppSettings.FamiliarEnabled) host.Add(new FamiliarChecker());
            }
            var grammar = Settings.AppSettings.GrammarEnabled || Settings.AppSettings.TypographyEnabled;
            var style = Settings.AppSettings.StyleEnabled && (Settings.AppSettings.StyleAdverbs || Settings.AppSettings.StyleDullVerbs);
            if ((grammar || style) && BookBridgeAllowed)
            {
                if (_bookBridge == null) _bookBridge = new Correction.Grammalecte.GrammalecteBridge();
                _bookBridge.SetLexicon(Correction.Grammalecte.PersonalLexicon.Build(projectWords, globalWords));
                if (grammar)
                    host.Add(new Correction.Grammalecte.GrammarChecker(_bookBridge)
                    {
                        UserOptions = profile.EffectiveGrammarOptions(),
                        KeepHouseTypography = true,
                        GrammarEnabled = Settings.AppSettings.GrammarEnabled,
                        TypographyEnabled = Settings.AppSettings.TypographyEnabled
                    });
                if (style)
                {
                    var checker = new Correction.Grammalecte.StyleChecker(_bookBridge)
                    {
                        AdverbsEnabled = Settings.AppSettings.StyleAdverbs,
                        DullVerbsEnabled = Settings.AppSettings.StyleDullVerbs,
                        DullVerbs = new List<string>(Settings.AppSettings.DullVerbs)
                    };
                    if (checker.Wanted) host.Add(checker);
                }
            }
            return host;
        }

        /// <summary>Les réglages des répétitions (30/12) : le rayon et les mots courants du profil de correction,
        /// les noms propres du projet. fixedNames : une copie, pour l'analyse hors du fil de l'interface ; null
        /// = relus à chaque passe (une fiche renommée, un mot enseigné comptent aussitôt).</summary>
        private void ConfigureRepetitions(RepetitionChecker checker, HashSet<string> fixedNames)
        {
            checker.Radius = Settings.AppSettings.RepetitionRadius;
            checker.Common = RepetitionChecker.CommonSet(Settings.AppSettings.EffectiveCorrection.CommonWords);
            if (fixedNames != null) checker.Names = delegate { return fixedNames; };
            else checker.Names = delegate { return ProjectNames(); };
        }

        /// <summary>Les noms propres du projet : les titres des fiches (hors corbeille) et les mots à capitale
        /// de son dictionnaire. Gardés tant que ni les fiches ni le dictionnaire ne changent.</summary>
        private HashSet<string> ProjectNames()
        {
            if (_project == null) return new HashSet<string>();
            var names = new List<string>();
            foreach (var item in _project.AllItems())
                if (item.Kind == ItemKind.Sheet && !string.IsNullOrWhiteSpace(item.Title) && !item.IsDescendantOf(_project.Trash)) names.Add(item.Title);
            foreach (var entry in _project.Lexicon)
                if (!string.IsNullOrEmpty(entry.Word)) names.Add(entry.Word);
            var stamp = string.Join("\n", names.ToArray());
            if (_projectNames == null || stamp != _projectNamesStamp)
            {
                _projectNames = RepetitionChecker.NameSet(names);
                _projectNamesStamp = stamp;
            }
            return _projectNames;
        }
        private HashSet<string> _projectNames;
        private string _projectNamesStamp;

        /// <summary>La phrase qui dit la panne des règles de contexte (panneau des relevés, page Correction).</summary>
        internal static string ContextIssueText(string issue)
        {
            return "Grammaire : les règles de contexte de Marabook ne répondent pas (" + issue + ") — Grammalecte continue sans elles.";
        }

        /// <summary>La panne des règles de contexte vue par l'analyse du livre, ou vide.</summary>
        internal string BookContextIssue { get { return _bookBridge == null ? "" : _bookBridge.ContextIssue; } }

        internal string BookBridgeStateForProbe { get { return _bookBridge == null ? "absent" : _bookBridge.State + " " + _bookBridge.StateDetail; } }

        /// <summary>La sonde peut tenir Grammalecte hors de l'analyse du livre (durée).</summary>
        internal bool BookBridgeAllowed = true;

        /// <summary>Les styles de l'écrit, pour l'analyse (les passages « sans correction »).</summary>
        internal StyleSheet BookStyles { get { return _styles; } }

        /// <summary>Le nom d'une règle écartée, pour la page Correction.</summary>
        internal static string DismissedRuleName(string ruleId) { return RuleName(ruleId); }

        /// <summary>Un « écarté ici » remis depuis la page : la mémoire de session l'oublie aussi.</summary>
        internal void RestoreSpotFromPage(BinderItem item, ProofSpot spot)
        {
            if (item == null || spot == null) return;
            ProofNotebook.ForgetDismissed(_project, item, spot); // sa ligne « Écarté » du carnet s'en va avec lui
            if (ReferenceEquals(item, _item)) { _checkHost.UnignoreSpot(spot); return; }
            item.ProofHere.RemoveAll(delegate(ProofSpot known) { return ReferenceEquals(known, spot) || known.Same(spot); });
        }

        /// <summary>L'écrit ouvert : aller à ce passage, sa fiche ouverte au panneau.</summary>
        internal bool ShowBookAlert(int paragraph, int start, int length, string ruleId)
        {
            if (_item == null || !ComposedActive) return false;
            GoToRange(paragraph, start, start + length);
            if (_findings == null) return false;
            foreach (var finding in _findings)
            {
                if (finding.ParagraphIndex != paragraph || finding.Start != start) continue;
                if (!string.IsNullOrEmpty(ruleId) && finding.RuleId != ruleId) continue;
                var group = _grouping != null ? _grouping.GroupOf(finding) : null;
                if (group == null) return false;
                SetPanelLevel(group.Level);
                OpenGroup(group, Math.Max(0, group.Findings.IndexOf(finding)), false);
                return true;
            }
            return false;
        }

        private void ShutdownBookProofing()
        {
            if (_bookBridge != null) _bookBridge.Dispose();
            _bookBridge = null;
        }
    }
}
