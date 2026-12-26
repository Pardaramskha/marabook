using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>L'AIDE DES FENÊTRES DE PARAMÉTRAGE (2.0.0, 23/12/2026, Rémi : « des tutos qui peuvent
    /// s'ouvrir lorsqu'une fenêtre de paramétrage est ouverte ») — F1 n'ouvrait que l'aide de la PAGE,
    /// et une fenêtre de dialogue le lui prenait : devant l'éditeur de modèles, un monde ou un
    /// calendrier, plus rien. Ici, chaque fenêtre de paramétrage a sa clé de page (« fenetre-… »),
    /// citée dans « (pages : …) » d'un sujet de Aide.md comme n'importe quelle page. La fenêtre gagne
    /// un bouton « ? » dans sa barre de titre (ModalChrome), et F1 y ouvre le même sujet — l'aide se
    /// pose PAR-DESSUS le dialogue, qui reste ouvert tel quel dessous, et se referme par F1 ou Échap.</summary>
    internal static class DialogHelp
    {
        private static HelpWindow _open;

        /// <summary>Chaque fenêtre et sa clé de page. Plusieurs fenêtres peuvent mener au même sujet (24/12, Rémi :
        /// « élargis le F1 à ce qui ne répond pas encore ») : une fenêtre sans sujet à elle ouvre celui de sa page.</summary>
        private static readonly KeyValuePair<Type, string>[] Table =
        {
            Pair<TemplatesDialog>("fenetre-modeles"), Pair<NewSheetDialog>("fenetre-fiche-nouvelle"),
            Pair<TimeSystemDialog>("fenetre-systeme"), Pair<WorldDialog>("fenetre-monde"),
            Pair<NewTimelineDialog>("fenetre-frise"), Pair<FragmentDialog>("fenetre-etendue"), Pair<ParallelDialog>("fenetre-parallelisme"),
            Pair<TimelineTypesDialog>("fenetre-types"), Pair<TimelineEventDialog>("fenetre-evenement"), Pair<TimeLinkDialog>("fenetre-lien-date"),
            Pair<EpochDialog>("fenetre-epoque"),
            Pair<MapImportDialog>("fenetre-carte-import"), Pair<MapLayoutDialog>("fenetre-planisphere"), Pair<MapShapeDialog>("fenetre-zone"),
            Pair<MapScaleDialog>("fenetre-echelle"), Pair<GuidesDialog>("fenetre-marqueurs"),
            Pair<DissonanceDialog>("fenetre-dissonances"), Pair<ChapteringDialog>("fenetre-chapitrage"), Pair<AggregateDialog>("fenetre-agregat"),
            Pair<RelationsEditorWindow>("fenetre-relations"), Pair<EncyclopediaExportDialog>("fenetre-encyclopedie"),
            Pair<ExportManagerDialog>("fenetre-export"), Pair<PreferencesDialog>("fenetre-preferences"),
            Pair<JournalDialog>("fenetre-journal"), Pair<SprintDialog>("fenetre-sprint"), Pair<DailyGoalDialog>("fenetre-objectif"),
            Pair<LexiconEntryDialog>("fenetre-mot"), Pair<UnknownWordsDialog>("fenetre-mots-inconnus"),
            Pair<PlanEntryDialog>("fenetre-brique"),
            Pair<NewBookDialog>("fenetre-livre-nouveau"), Pair<BookOptionsDialog>("fenetre-livre-options"), Pair<HeaderFooterDialog>("fenetre-entete"),
            Pair<StylesDialog>("fenetre-styles"),
            Pair<ProofOptionsDialog>("fenetre-correcteur"), Pair<TypographyOptionsDialog>("fenetre-typographie"),
            Pair<ConjugatorDialog>("fenetre-conjugueur"),
            Pair<SendReviewDialog>("fenetre-envoi-relecture"), Pair<ReviewWindow>("fenetre-relecture")
        };

        private static KeyValuePair<Type, string> Pair<T>(string page) where T : Window { return new KeyValuePair<Type, string>(typeof(T), page); }

        /// <summary>La clé de page de cette fenêtre, ou null : elle n'a pas d'aide à elle.</summary>
        public static string PageOf(Window window)
        {
            if (window == null) return null;
            foreach (var pair in Table) if (pair.Key.IsInstanceOfType(window)) return pair.Value;
            return null;
        }

        /// <summary>Toutes les clés que PageOf peut rendre : la sonde vérifie que chacune a son sujet.</summary>
        public static string[] Pages
        {
            get
            {
                var pages = new string[Table.Length];
                for (var i = 0; i < Table.Length; i++) pages[i] = Table[i].Value;
                return pages;
            }
        }

        public static bool Has(Window window) { return PageOf(window) != null; }

        /// <summary>L'étiquette d'une case qui CAPTURE un raccourci (Préférences › Raccourcis) : F1 tapé là est un
        /// raccourci qu'on attribue, pas une demande d'aide.</summary>
        public const string CaptureTag = "shortcut-capture";

        /// <summary>F1 est-il pressé ? Le raccourci de « Aide de cette page », tel que réglé dans les Préférences.</summary>
        public static bool IsHelpKey(KeyEventArgs e)
        {
            string name;
            Settings.KeyModifiers modifiers;
            Key key;
            if (!AppSettings.ParseGesture(AppSettings.Gesture("help"), out name, out modifiers) || !Geo.TryKey(name, out key)) { key = Key.F1; modifiers = Settings.KeyModifiers.None; }
            var source = e.Source as Control;
            if (source != null && (source.Tag as string) == CaptureTag) return false;
            return e.Key == key && e.KeyModifiers == Geo.ToAvalonia(modifiers);
        }

        /// <summary>Ouvre l'aide de cette fenêtre, par-dessus elle ; la referme si elle y est déjà.
        /// Faux : la fenêtre n'a pas d'aide (ou les fichiers de l'aide manquent).</summary>
        public static bool Toggle(Window window)
        {
            if (_open != null) { var old = _open; _open = null; try { old.Close(); } catch (Exception) { } return true; }
            var page = PageOf(window);
            if (page == null || window == null || !window.IsVisible) return false;
            var topic = MainWindow.HelpBookNow().ForPage(page);
            if (topic == null) return false;
            // Comme F1 sur une page : les étapes du niveau ; si le niveau n'y montre rien, toutes.
            IList<HelpStep> steps = topic.StepsFor(HelpLevels.Of(AppSettings.Profile));
            if (steps.Count == 0) steps = topic.Steps;
            if (steps.Count == 0) return false;
            var help = new HelpWindow();
            _open = help;
            help.Finished += delegate { if (ReferenceEquals(_open, help)) _open = null; };
            // Le dialogue se ferme (Échap sur lui ne peut plus arriver, mais l'appelant peut le fermer) : l'aide part avec.
            EventHandler closed = null;
            closed = delegate { window.Closed -= closed; if (ReferenceEquals(_open, help)) { _open = null; try { help.Close(); } catch (Exception) { } } };
            window.Closed += closed;
            help.ShowSteps(topic.Title, steps);
            help.Show(window);
            return true;
        }

        // — Sonde.
        internal static HelpWindow OpenForProbe { get { return _open; } }
    }
}
