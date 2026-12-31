using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>La sonde des FRISES (1.2.0) sur le projet d'exemple : la racine
    /// « Frises » et sa page, une frise ouverte (onglets des ères, filtres,
    /// zoom, minimap, Général du rail), la fenêtre d'une brique (assignation
    /// en deux temps), « Temporalité par segments », le lien de date (Ctrl+!)
    /// dans une fiche, l'Époque de la bibliothèque et le crâne des morts.</summary>
    public static partial class Probes
    {
        private static async Task ProbeTimelines(MainWindow shell)
        {
            try
            {
                // Jouée seule, la cible lève elle-même le voile de l'accueil : sous lui, la coquille est
                // désactivée et le champ d'une fiche ne prend pas le clavier (lot S, 30/12).
                shell.HideVeilForProbe();
                var project = shell.Project;
                var root = project.Category(Project.KeyTimelines);
                var timeline = Timelines.FindByTitle(project, TimelineSamples.TimelineTitle);
                Check(root != null && timeline != null && Timelines.All(project).Count == 2, "le projet d'exemple a sa racine « Frises » et ses deux frises");
                if (root == null || timeline == null) return;
                // 16/11 (lot 11) : les frises sont SORTIES de l'Astrolabe — « Chronologie » (les frises), « Astrolabe » (systèmes et mondes), « Cartes ».
                var rows = shell.Binder.TopRowsForProbe();
                var astrolabeRoot = project.Category(Project.KeyAstrolabe);
                var mapsRoot = project.Category(Project.KeyMaps);
                Check(rows.Contains("Chronologie") && rows.Contains("Astrolabe") && rows.Contains("Cartes") && !rows.Contains("Frises") && root.Title == "Chronologie",
                    "la Pile montre « Chronologie » (les frises), « Astrolabe » et « Cartes » (" + string.Join(", ", rows.ToArray()) + ")");
                // Lot 12 (16/11) : la Chronologie est passée dans « Univers », juste sous l'Astrolabe.
                Check(BinderView.SectionNames().Contains("Univers") && rows.IndexOf("Univers") >= 0 && rows.IndexOf("Astrolabe") == rows.IndexOf("Univers") + 1
                    && rows.IndexOf("Chronologie") == rows.IndexOf("Astrolabe") + 1 && rows.IndexOf("Cartes") == rows.IndexOf("Chronologie") + 1,
                    "la section « Univers » porte l'Astrolabe, la Chronologie juste dessous, puis les Cartes (" + string.Join(", ", rows.ToArray()) + ")");
                Check(Icons.Has("pile-frises") && Icons.Has("frise") && Icons.Has("death-skull") && Icons.Has("pile-chronologie") && Icons.Has("pile-cartes")
                    && ItemIcons.DefaultSvg(root) == "pile-chronologie" && ItemIcons.DefaultSvg(astrolabeRoot) == "pile-frises" && ItemIcons.DefaultSvg(mapsRoot) == "pile-cartes" && ItemIcons.DefaultSvg(timeline) == "frise",
                    "les icônes : l'horloge (clockwork) pour la Chronologie, l'astrolabe pour l'Astrolabe, le monde (world) pour les Cartes, le diagramme pour une frise");

                // — La page de la Chronologie : les frises, rien qu'elles.
                shell.Binder.SelectItem(root.Id);
                await Settle();
                var chronology = shell.TimelineHubForProbe;
                Check(chronology.IsVisible && chronology.ChronologyForProbe && chronology.TimelineRowsForProbe == 2 && shell.VisibleView == "timelines",
                    "la racine « Chronologie » ouvre la page des frises : deux frises (" + chronology.TimelineRowsForProbe + ")");
                Check(chronology.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return b.Text == "Chronologie" && b.FontSize >= 16; })
                    && !chronology.GetVisualDescendants().OfType<Control>().Any(delegate(Control c) { return Equals(c.Tag, "hub-system") || Equals(c.Tag, "hub-chain-node"); }),
                    "la page s'appelle « Chronologie » ; ni système temporel ni chaîne : c'est l'affaire de l'Astrolabe");
                Check(chronology.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return (b.Text ?? "").StartsWith("Posée sur « ") && (b.Text ?? "").Contains("toute sa durée"); }),
                    "une frise dit le système sur lequel elle est posée, et son étendue (toute sa durée)");
                Check(chronology.NewTimelineEnabledForProbe && !chronology.LocksShownForProbe && !chronology.ParallelEnabledForProbe,
                    "avec un système, « Nouvelle frise » est offert ; « Parallélisme » est grisé tant que deux frises ne partagent pas un système");
                Shot(chronology, "frises-1-page.png");

                // — La page de l'Astrolabe : les systèmes temporels et les mondes.
                shell.Binder.SelectItem(astrolabeRoot.Id);
                await Settle();
                var hub = shell.AstrolabeHubForProbe;
                Check(hub.IsVisible && !hub.ChronologyForProbe && hub.SystemCardsForProbe == 2 && shell.VisibleView == "astrolabe" && !chronology.IsVisible,
                    "la racine « Astrolabe » ouvre sa page : deux systèmes temporels (" + hub.SystemCardsForProbe + ")");
                Check(hub.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return b.Text == "Astrolabe" && b.FontSize >= 16; }), "la page s'appelle « Astrolabe »");
                Check(hub.GetVisualDescendants().OfType<Button>().Count(delegate(Button b) { return Equals(b.Tag, "hub-system-calculator"); }) == 2, "chaque tuile de système a son bouton « Calculateur de dates »");
                Check(hub.NewWorldEnabledForProbe && !hub.LocksShownForProbe
                    && !hub.GetVisualDescendants().OfType<Control>().Any(delegate(Control c) { return Equals(c.Tag, "hub-timeline") || Equals(c.Tag, "hub-new-timeline") || Equals(c.Tag, "hub-chain") || Equals(c.Tag, "hub-chain-node"); }),
                    "2.0.0 : plus de chaîne numérotée ; aucune frise sur cette page");
                {
                    var newSystem = hub.GetVisualDescendants().OfType<Button>().First(delegate(Button b) { return Equals(b.Tag, "hub-new-system"); });
                    var newWorld = hub.GetVisualDescendants().OfType<Button>().First(delegate(Button b) { return Equals(b.Tag, "hub-new-world"); });
                    var firstCard = hub.GetVisualDescendants().OfType<Control>().First(delegate(Control c) { return Equals(c.Tag, "hub-system"); });
                    var top = newSystem.TranslatePoint(new Point(0, 0), hub); var cardTop = firstCard.TranslatePoint(new Point(0, 0), hub);
                    Check(top != null && cardTop != null && top.Value.Y < cardTop.Value.Y && newWorld.Bounds.Height > 0, "« Nouveau système » et « Nouveau monde » sont en haut de leur colonne, sous le titre, avant les tuiles");
                }
                // Lot 12 (Rémi) : ni l'avis « les frises ont leur propre racine », ni le raccourci vers la Chronologie.
                Check(!hub.GetVisualDescendants().OfType<Control>().Any(delegate(Control c) { return Equals(c.Tag, "hub-elsewhere") || Equals(c.Tag, "hub-to-chronology"); })
                    && !hub.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return (b.Text ?? "").Contains("propre racine"); }),
                    "la page de l'Astrolabe n'a plus d'avis sur la Chronologie, ni de raccourci vers elle");
                Check(hub.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return (b.Text ?? "").Contains("Porte la frise") || (b.Text ?? "").Contains("Porte les frises"); }),
                    "la tuile d'un système dit toujours les frises qu'il porte");
                Check(hub.GetVisualDescendants().OfType<Button>().Any(delegate(Button b) { return Equals(b.Tag, "hub-system-remove") && !b.IsEnabled; })
                    && hub.GetVisualDescendants().OfType<Control>().Any(delegate(Control c) { return Equals(c.Tag, "hub-system-locked"); }), "un système qui porte une frise : « Retirer » est bloqué, et la raison est dite");
                var bareHub = new TimelineHubView();
                bareHub.Load(Project.CreateNew());
                Check(!bareHub.NewWorldEnabledForProbe && bareHub.LocksShownForProbe && bareHub.OurSystemOfferedForProbe && bareHub.SystemCardsForProbe == 0,
                    "un projet sans système temporel : « Nouveau monde » est bloqué, la raison est dite, et le calendrier de notre monde est offert en un clic");
                var bareChronology = new TimelineHubView(true);
                bareChronology.Load(Project.CreateNew());
                Check(!bareChronology.NewTimelineEnabledForProbe && bareChronology.LocksShownForProbe
                    && bareChronology.GetLogicalDescendants().OfType<Button>().Any(delegate(Button b) { return Equals(b.Tag, "hub-to-astrolabe"); }),
                    "une Chronologie sans système : « Nouvelle frise » est bloqué, et un bouton mène à l'Astrolabe");
                Shot(hub, "astrolabe-1-page.png");


                // — Une frise ouverte.
                shell.Binder.SelectItem(timeline.Id);
                await Settle();
                var view = shell.TimelineForProbe;
                Check(view.IsVisible && view.ShowsItem(timeline), "une frise s'ouvre dans sa vue");
                Check(view.TabCountForProbe == 4 && view.TabForProbe == -1, "quatre étendues : « Tout » et les trois ères (" + view.TabCountForProbe + ")");
                Check(shell.GetVisualDescendants().OfType<Button>().Any(delegate(Button b) { return Equals(b.Tag, "timeline-zoom-fit") && b.IsEffectivelyVisible; })
                    && !view.GetVisualDescendants().OfType<Button>().Any(delegate(Button b) { return Equals(b.Tag, "timeline-zoom-fit"); }), "− + « Tout voir » se tiennent en bas à droite de la fenêtre, dans la barre d'état");
                Check(view.SpanShownForProbe && view.SpanLabelForProbe == "Étendue : Tout" && view.SpanChoicesForProbe() == 4, "…dans le bouton « Étendue », quatre boutons radio (" + view.SpanLabelForProbe + ", " + view.SpanChoicesForProbe() + ")");
                Check(view.PlacedCountForProbe == 15, "les quinze briques sont posées : douze de la frise, trois nées des fiches (" + view.PlacedCountForProbe + ")");
                Check(view.MinimapShownForProbe, "la minimap est là");
                var labels = view.RulerLabelsForProbe();
                Check(labels.Count >= 4 && labels.Any(delegate(string l) { return l.StartsWith("E2."); }) && labels.Any(delegate(string l) { return l.StartsWith("E1."); }),
                    "la règle est graduée dans la notation, par ère (" + string.Join(", ", labels.Take(8).ToArray()) + "…)");
                var general = view.InspectorTextsForProbe();
                Check(general.Any(delegate(string s) { return s.Contains("15 événements"); }), "Général du rail : le nombre d'événements");
                Check(general.Any(delegate(string s) { return s.Contains("Durée totale de la temporalité") && s.Replace(' ', ' ').Replace(' ', ' ').Contains("2 154 ans"); }), "…la durée totale de la temporalité (2 154 ans)");
                Check(general.Any(delegate(string s) { return s.Contains("Années dans les segments") && s.Replace(' ', ' ').Replace(' ', ' ').Contains("2 034 ans"); }),
                    "…les années dans les segments seuls, sans les années négatives (2 034 ans : 800 + 1 200 + 34)");
                Check(general.Any(delegate(string s) { return s.Contains("Ère des Phares") && s.Replace(' ', ' ').Replace(' ', ' ').Contains("1 200 ans"); }), "…et la durée de chaque ère");
                Check(shell.InspectorKindForProbe.StartsWith("Frise"), "…sous le genre « Frise — son système » (" + shell.InspectorKindForProbe + ")");
                Shot(view, "frises-2-tout.png");

                // — Lot 4 (14/11) : le repère du survol.
                {
                    var byTitle = new Func<string, string>(delegate(string title) { var found = view.Item.Timeline.Events.Find(delegate(TimelineEvent e) { return e.Title == title; }); return found == null ? "?" : found.Id; });
                    Check(view.PointedLabelForProbe == null && view.PointedEventsForProbe().Count == 0, "sans curseur sur la frise : ni repère ni brique éclairée");
                    view.PointAtForProbe(800 + 904.5);
                    await Settle();
                    Check(view.PointedLabelForProbe == "E2.905", "le curseur sur la frise dit l'année pointée (" + view.PointedLabelForProbe + ")");
                    Check(view.PointedEventsForProbe().Count == 1 && view.PointedEventsForProbe()[0] == byTitle("Le livre des marées"), "…et l'événement de cette année s'éclaire");
                    Shot(view, "frises-23-survol.png");
                    view.PointAtForProbe(800 + 440.2);
                    await Settle();
                    Check(view.PointedLabelForProbe == "E2.441" && view.PointedEventsForProbe().Contains(byTitle("Les Quarante Hivers")), "une année au milieu d'une période éclaire la période (" + view.PointedLabelForProbe + ")");
                    view.PointAtForProbe(800 + 300.5);
                    await Settle();
                    Check(view.PointedLabelForProbe == "E2.301" && view.PointedEventsForProbe().Count == 0, "une année sans rien : le repère seul");
                    Check(!view.SurfaceHasTipForProbe, "…une étiquette dessinée, pas une infobulle à flèche");
                    view.SelectTabForProbe(2);
                    await Settle();
                    view.PointAtForProbe(2000 + 20.5);
                    await Settle();
                    Check(view.PointedBandWidthForProbe > 8, "le repère couvre toute la largeur de l'année pointée (" + view.PointedBandWidthForProbe.ToString("0.#") + " px dans l'onglet d'une ère)");
                    Shot(view, "frises-27-survol-annee.png");
                    view.SelectTabForProbe(-1);
                    await Settle();
                    view.PointAtForProbe(null);
                    await Settle();
                }

                // — Lot 4 puis 5 : le calculateur de dates, UN onglet du rail (à la demande, épinglable).
                {
                    var panelBefore = AppSettings.RightPanel;
                    var pinnedBefore = AppSettings.CalculatorPinned;
                    shell.PinCalculatorForProbe(false);
                    await Settle();
                    Check(!shell.HasCalculatorForProbe && !shell.RailHasTabForProbe(RightPanel.Calculator), "tant qu'on ne l'a pas demandé, le rail n'a pas d'onglet Calculateur");
                    TimePoint clicked;
                    view.System.TryParse("14 Noroît E3.30", out clicked);
                    var menu = view.MenuForProbe(clicked);
                    Check(menu.Items.OfType<MenuItem>().Any(delegate(MenuItem m) { return Equals(m.Tag, "timeline-menu-calculator"); }), "clic droit sur un point de la frise : « Calculateur de dates… »");
                    view.RequestCalculatorForProbe(clicked);
                    await Settle();
                    var calculator = shell.CalculatorPanelForProbe;
                    Check(shell.HasCalculatorForProbe && shell.RailHasTabForProbe(RightPanel.Calculator) && AppSettings.RightPanel == RightPanel.Calculator && calculator.IsEffectivelyVisible,
                        "demandé : l'onglet paraît au rail et le Calculateur prend la colonne");
                    Check(shell.RailTabRankForProbe(RightPanel.Calculator) == shell.RailTabRankForProbe(RightPanel.Notebook) + 1, "…sous le Carnet");
                    Check(calculator.FromForProbe == "14 Noroît E3.30" && calculator.SystemForProbe == view.System.Name && calculator.SystemChoicesForProbe == 2, "il s'ouvre à la date pointée, sur le système de la frise (" + calculator.FromForProbe + ")");
                    Check(shell.OwnedWindows.OfType<Window>().All(delegate(Window w) { return !(w.Title ?? "").StartsWith("Calculateur"); }), "…et ce n'est plus une fenêtre : un seul calculateur");
                    calculator.SetSumForProbe("1 Aubemer E3.1", false, "", "", "", "36");
                    await Settle();
                    Check(calculator.SumForProbe == "1 Vent-Neuf E3.1", "1 Aubemer + 36 jours = 1 Vent-Neuf (" + calculator.SumForProbe + ")");
                    calculator.SetSumForProbe("1 Aubemer E3.1", false, "2", "1", "1", "3");
                    await Settle();
                    Check(calculator.SumForProbe == "10 Vent-Neuf E3.3", "+ 2 ans, 1 mois, 1 semaine (6 jours) et 3 jours = 10 Vent-Neuf E3.3 (" + calculator.SumForProbe + ")");
                    Check(calculator.SumDetailForProbe.Contains("Ère des Grandes Marées") && calculator.SumDetailForProbe.Contains("jour 46 de l'année"), "…avec le jour de la semaine, l'ère et le rang du jour (" + calculator.SumDetailForProbe + ")");
                    calculator.SetSumForProbe("1 Aubemer E3.1", true, "", "", "", "1");
                    await Settle();
                    Check(calculator.SumForProbe == "36 Longue-Nuit E2.1200", "retirer un jour au premier jour d'une ère : la veille, dans l'ère d'avant (" + calculator.SumForProbe + ")");
                    calculator.SetBetweenForProbe("3 Brisants E3.30", "20 Noroît E3.30");
                    await Settle();
                    Check(calculator.BetweenForProbe == "4 mois et 17 jours" && calculator.BetweenDetailForProbe.Contains("161 jours") && calculator.BetweenDetailForProbe.Contains("26 semaines et 5 jours"),
                        "du 3 Brisants au 20 Noroît : 4 mois et 17 jours, 161 jours (" + calculator.BetweenForProbe + " — " + calculator.BetweenDetailForProbe + ")");
                    calculator.SetSumForProbe("n'importe quoi", false, "", "", "", "1");
                    await Settle();
                    Check(calculator.SumForProbe == "—", "une date illisible : pas de résultat");
                    calculator.SetSumForProbe("1 Aubemer E3.1", false, "2", "1", "1", "3");
                    await Settle();
                    Shot(calculator, "frises-24-calculateur.png");
                    // Demandé une seconde fois : le même panneau, à la nouvelle date.
                    view.RequestCalculatorForProbe(new TimePoint(2000 + 7, 4, 12));
                    await Settle();
                    Check(ReferenceEquals(calculator, shell.CalculatorPanelForProbe) && calculator.FromForProbe == "12 Sel E3.8", "redemandé ailleurs : le même calculateur, à la nouvelle date (" + calculator.FromForProbe + ")");
                    // Fermé sans épingle : l'onglet s'en va. Épinglé : il reste.
                    shell.CloseCalculatorForProbe();
                    await Settle();
                    Check(!shell.HasCalculatorForProbe && !shell.RailHasTabForProbe(RightPanel.Calculator) && AppSettings.RightPanel != RightPanel.Calculator, "fermé sans épingle : l'onglet quitte le rail");
                    view.RequestCalculatorForProbe(clicked);
                    await Settle();
                    shell.PinCalculatorForProbe(true);
                    await Settle();
                    shell.CloseCalculatorForProbe();
                    await Settle();
                    Check(calculator.PinnedForProbe && shell.HasCalculatorForProbe && shell.RailHasTabForProbe(RightPanel.Calculator), "épinglé puis fermé : l'onglet reste au rail");
                    shell.PinCalculatorForProbe(pinnedBefore);
                    shell.SetRightPanelForProbe(panelBefore);
                    await Settle();
                }

                // — Lot 4 : la vue Calendrier et ses orphelins.
                {
                    var calendar = view.CalendarForProbe;
                    Func<string, TimePoint> date = delegate(string notation) { TimePoint point; view.System.TryParse(notation, out point); return point; };
                    Check(view.ModeLabelForProbe == "Frise" && view.ModeChoicesForProbe().Count == 3 && view.ModeChoicesForProbe()[0] == "Frise (icône)" && view.ModeChoicesForProbe()[1] == "Calendrier (icône)" && view.ModeChoicesForProbe()[2] == "Liste (icône)"
                        && Icons.Has("frise") && Icons.Has("fiche-evenement"), "le mode : trois boutons-icônes à infobulle — Frise, Calendrier, Liste (" + string.Join(", ", view.ModeChoicesForProbe().ToArray()) + ")");
                    view.SetCalendarMode(true);
                    await Settle();
                    Check(view.CalendarMode && calendar.IsVisible && !view.SurfaceShownForProbe && view.ModeLabelForProbe == "Calendrier", "« Calendrier » remplace la frise et sa minimap ; le bouton dit le mode");
                    Check(calendar.TitleForProbe == "Aubemer (1) · E2.1" && calendar.EventsOfDayForProbe(1).Contains("Serment des Gardiens"), "il s'ouvre au premier événement daté au jour (" + calendar.TitleForProbe + ")");
                    Check(calendar.ColumnsForProbe == 6 && calendar.DayCellsForProbe == 36, "une colonne par jour de la semaine (6), une case par jour du mois (36)");
                    Check(calendar.OrphansForProbe("calendar-orphans-month").Count == 0 && calendar.OrphansForProbe("calendar-orphans-elsewhere").Contains("Guerre des Brumes")
                        && calendar.OrphansForProbe("calendar-orphans-elsewhere").Contains("Le livre des marées"), "les événements datés à l'année sont des orphelins, rangés « ailleurs dans la frise »");
                    calendar.JumpForProbe(1);
                    await Settle();
                    Check(calendar.TitleForProbe == "Aubemer (1) · E2.430" && calendar.OrphansForProbe("calendar-orphans-year").Contains("Les Quarante Hivers"), "« Événement suivant » mène à l'année du prochain ; l'orphelin y est « cette année » (" + calendar.TitleForProbe + ")");
                    view.GoTo(date("14 Noroît E3.30"));
                    await Settle();
                    Check(calendar.TitleForProbe.StartsWith("Noroît (") && calendar.TitleForProbe.EndsWith(") · E3.30"), "« Aller à » déplace le calendrier (" + calendar.TitleForProbe + ")");
                    Check(calendar.EventsOfDayForProbe(14).Contains("La grande marée") && calendar.EventsOfDayForProbe(14).Contains("Le marabout et la mer"), "le 14 Noroît : l'événement du jour et la période qui le couvre");
                    Check(calendar.EventsOfDayForProbe(20).Contains("Le marabout et la mer") && calendar.EventsOfDayForProbe(21).Count == 0, "la période s'arrête à son dernier jour (le 20)");
                    // — 16/11 : une période = une brique continue par ligne de semaine, plus une brique par jour.
                    {
                        var periodBars = calendar.SpanBarsDetailForProbe().FindAll(delegate(string bar) { return bar.StartsWith("Le marabout et la mer:"); });
                        var covered = 0;
                        foreach (var bar in periodBars) covered += int.Parse(bar.Substring(bar.LastIndexOf(':') + 1));
                        Check(periodBars.Count >= 3 && periodBars.Count <= 4 && covered == 20, "la période tient en " + periodBars.Count + " briques continues (une par ligne) couvrant ses 20 jours du mois, son titre une fois par ligne (" + string.Join(", ", periodBars.ToArray()) + ")");
                    }
                    Check(calendar.ColumnOfDayForProbe(14) == view.System.WeekDays.IndexOf(view.System.WeekDayOf(date("14 Noroît E3.30"))), "chaque jour tombe dans la colonne de son jour de semaine");
                    Check(calendar.OrphansForProbe("calendar-orphans-year").Count == 0 && calendar.OrphansForProbe("calendar-orphans-month").Count == 0, "rien d'orphelin en E3.30");
                    Shot(view, "frises-25-calendrier.png");
                    calendar.ShiftMonthForProbe(1);
                    await Settle();
                    Check(calendar.TitleForProbe == "Longue-Nuit (10) · E3.30" && calendar.DayCellsForProbe == 41, "le mois suivant : Longue-Nuit, 41 jours cette année bissextile (" + calendar.DayCellsForProbe + ")");
                    calendar.ShiftMonthForProbe(1);
                    await Settle();
                    Check(calendar.TitleForProbe == "Aubemer (1) · E3.31", "…puis l'année suivante (" + calendar.TitleForProbe + ")");
                    // — 16/11 : l'année se clique et se réécrit.
                    calendar.EditYearForProbe("E3.30");
                    await Settle();
                    Check(calendar.TitleForProbe == "Aubemer (1) · E3.30" && !calendar.EditingYearForProbe, "l'année réécrite (E3.30) : le calendrier y va, le mois ne bouge pas (" + calendar.TitleForProbe + ")");
                    calendar.EditYearForProbe("n'importe quoi");
                    await Settle();
                    Check(calendar.EditingYearForProbe && calendar.TitleForProbe == "Aubemer (1) · E3.30", "une année illisible : le champ attend, le calendrier ne bouge pas");
                    calendar.CancelYearEditForProbe();
                    calendar.EditYearForProbe("14 Noroît E3.30");
                    await Settle();
                    Check(calendar.TitleForProbe.StartsWith("Noroît (") && calendar.TitleForProbe.EndsWith(") · E3.30"), "une date entière écrite à la place de l'année mène aussi à son mois (" + calendar.TitleForProbe + ")");
                    // — 16/11 : l'année en damiers, un par mois.
                    calendar.SetYearModeForProbe(true);
                    await Settle();
                    var busyDays = 0;
                    for (var m = 1; m <= calendar.MiniMonthsForProbe; m++) busyDays += calendar.MiniBusyDaysForProbe(m);
                    Check(calendar.YearModeForProbe && calendar.MiniMonthsForProbe == 10 && calendar.MiniTitleForProbe(1) == "Aubemer (1)" && calendar.TitleForProbe == "E3.30" && !calendar.MonthStepsShownForProbe && calendar.DayCellsForProbe == 0,
                        "l'icône Calendrier : dix damiers, « Aubemer (1) » en tête du premier ; l'en-tête ne dit plus que l'année (" + calendar.TitleForProbe + ")");
                    Check(busyDays >= 7 && busyDays < 365, "…les jours que couvre « Le marabout et la mer » (jusqu'au 20 Noroît) y sont teintés, pas les autres (" + busyDays + ")");
                    Shot(view, "frises-27-calendrier-annee.png");
                    calendar.OpenMiniMonthForProbe(10);
                    await Settle();
                    Check(!calendar.YearModeForProbe && calendar.TitleForProbe == "Longue-Nuit (10) · E3.30" && calendar.MonthStepsShownForProbe && calendar.DayCellsForProbe == 41, "un clic sur un damier ouvre son mois en grand (" + calendar.TitleForProbe + ")");
                    // — 16/11 : le bouton « précédent » de la souris défait d'abord les pas du calendrier.
                    Check(view.TryStepBack() && calendar.YearModeForProbe && calendar.TitleForProbe == "E3.30", "« précédent » : du mois ouvert, retour à l'année en damiers (" + calendar.TitleForProbe + ")");
                    Check(view.TryStepBack() && !calendar.YearModeForProbe && calendar.TitleForProbe.StartsWith("Noroît ("), "…puis de l'année au mois d'où l'on venait (" + calendar.TitleForProbe + ")");
                    Check(!view.TryStepBack(), "…et plus rien à défaire : le bouton reprend son rôle (quitter la frise)");
                    view.GoTo(date("12 Sel E3.8"));
                    await Settle();
                    Check(calendar.EventsOfDayForProbe(12).Any(delegate(string title) { return title.Contains("Keira"); }), "une naissance née d'une fiche a sa case (12 Sel E3.8)");
                    // — 16/11 : double-clic sur une naissance née d'une fiche = la fenêtre de l'événement, réduite à sa date.
                    {
                        Func<int, bool> keiraOn = delegate(int day) { return calendar.EventsOfDayForProbe(day).Any(delegate(string title) { return title.Contains("Keira"); }); };
                        var keiraBirth = view.DerivedForProbe("Keira");
                        var keiraOfBirth = keiraBirth == null ? null : project.FindById(keiraBirth.LinkId);
                        Check(keiraBirth != null && keiraOfBirth != null, "la brique de naissance mène à sa fiche");
                        if (keiraBirth != null && keiraOfBirth != null)
                        {
                            view.EditForProbe(keiraBirth);
                            await Settle();
                            var lifeDialog = OpenWindow<TimelineEventDialog>();
                            Check(lifeDialog != null && lifeDialog.LifeModeForProbe && lifeDialog.GetVisualDescendants().OfType<Button>().Any(delegate(Button b) { return Equals(b.Tag, "event-go-to-sheet"); }),
                                "double-clic sur la naissance : la fenêtre de l'événement s'ouvre (plus la fiche), réduite à la date, avec « Aller à la fiche »");
                            if (lifeDialog != null)
                            {
                                Shot(lifeDialog, "frises-28-naissance-depuis-la-frise.png");
                                lifeDialog.SetStartForProbe("15 Sel E3.8");
                                lifeDialog.AcceptForProbe();
                                await Settle();
                                Check(keiraOn(15) && !keiraOn(12) && (Epochs.FieldValue(project, keiraOfBirth, SheetDefaults.FieldBirthDate) ?? "").Contains("15 Sel E3.8"),
                                    "la date changée dans la fenêtre : la brique passe au 15, et le champ « Date de naissance » de la fiche aussi (" + Epochs.FieldValue(project, keiraOfBirth, SheetDefaults.FieldBirthDate) + ")");
                                Check(shell.UndoForProbe(), "…et cela s'annule");
                                await Settle();
                                Check(keiraOn(12) && !keiraOn(15) && (Epochs.FieldValue(project, keiraOfBirth, SheetDefaults.FieldBirthDate) ?? "").Contains("12 Sel E3.8"), "Ctrl+Z rend le 12 Sel E3.8, sur la fiche comme sur la frise");
                            }
                        }
                    }
                    view.GoTo(date("E2.1141"));
                    await Settle();
                    Check(calendar.OrphansForProbe("calendar-orphans-year").Any(delegate(string title) { return title.Contains("marabout"); }), "…et une naissance datée à l'année est orpheline");
                    Shot(view, "frises-26-calendrier-orphelins.png");
                    view.SetCalendarMode(false);
                    await Settle();
                    Check(!view.CalendarMode && view.SurfaceShownForProbe && !calendar.IsVisible, "« Frise » ramène la frise");
                }

                // — Lot 5 (14/11) : un MONDE — sa taille, ses saisons, ses lunes — et ce qu'il donne au calendrier.
                {
                    Func<string, string> plain = delegate(string text) { return (text ?? "").Replace('\u202f', ' ').Replace('\u00a0', ' '); };
                    var hubNow = shell.AstrolabeHubForProbe;
                    Check(project.Worlds.Count == 0 && !view.InspectorHasTagForProbe("timeline-world"), "un projet sans monde : rien au Général de la frise");
                    var worldTask = WorldDialog.Edit(shell, project, shell.NewWorldDraftForProbe(), true);
                    await Settle();
                    var worldDialog = OpenWindow<WorldDialog>();
                    Check(worldDialog != null && (worldDialog.Title ?? "") == "Nouveau monde", "la fenêtre d'un nouveau monde s'ouvre");
                    WorldChoice choice = null;
                    if (worldDialog != null)
                    {
                        // — 15/11 : un monde neuf arrive prérempli des données du nôtre, et le dit.
                        Check(worldDialog.NoticeShownForProbe, "un monde neuf : le bandeau vert dit que les données préremplies sont celles de notre monde");
                        Check(worldDialog.CircumferenceForProbe == "40075" && worldDialog.SeasonRowsForProbe == 4 && worldDialog.SeasonDayForProbe(0) == "79" && worldDialog.SunRowsForProbe == 1 && worldDialog.MoonRowsForProbe == 1,
                            "…prérempli : 40 075 km, quatre saisons (le printemps le jour 79), un soleil, une lune (" + worldDialog.CircumferenceForProbe + ")");
                        Check(worldDialog.SolarYearForProbe == "" && !worldDialog.FixDriftShownForProbe && worldDialog.DriftForProbe.StartsWith("Aucun glissement"), "…sauf la durée réelle de l'année, laissée vide : un monde neuf ne glisse pas (16/11)");
                        Check(worldDialog.NoCalendarNoticeForProbe && !worldDialog.FactorOpenForProbe, "sans calendrier, un bandeau prévient que ce ciel ne s'affichera nulle part ; le calculateur de circonférence est replié (16/11)");
                        // Lot 16 (17/11) : la fenêtre du monde fait peau neuve.
                        Check(worldDialog.ColumnTabsForProbe && worldDialog.Width >= 940, "la fenêtre du monde : ses onglets en colonne, à gauche, comme les Préférences — et elle s'est élargie (" + worldDialog.Width + " px)");
                        Check(worldDialog.ToolSectionsForProbe == 3, "trois sections « outil », teintées de bleu : le Calculateur de circonférence et les deux « Ce que ce ciel déclenche » (" + worldDialog.ToolSectionsForProbe + ")");
                        Check(worldDialog.SeasonBlocksForProbe && worldDialog.BodyBlocksHoverForProbe, "chaque saison, chaque soleil, chaque satellite est un bloc arrondi qui se teinte au survol");
                        Check(worldDialog.LookButtonsHaveIconForProbe && !worldDialog.HasSunSizeFieldForProbe, "« Personnaliser… » porte l'icône des Cartes ; la taille d'un soleil a quitté sa ligne pour cette fenêtre");
                        Shot(worldDialog, "astrolabe-5-monde-prerempli.png");
                        // — 15/11 : les calendriers en puces — la liste, « Ajouter », la puce.
                        Check(worldDialog.AvailableCountForProbe == 2 && worldDialog.ChipCountForProbe == 0 && !worldDialog.AddButtonShownForProbe, "les calendriers : une liste déroulante de deux, aucune puce, pas encore de bouton « Ajouter »");
                        worldDialog.PickAvailableForProbe(0);
                        await Settle();
                        Check(worldDialog.AddButtonShownForProbe, "…un calendrier choisi : « Ajouter » paraît");
                        worldDialog.AddPickedForProbe(); // le Calendrier des Marées vit dans ce monde
                        await Settle();
                        Check(worldDialog.ChipCountForProbe == 1 && worldDialog.AvailableCountForProbe == 1 && !worldDialog.AddButtonShownForProbe && !worldDialog.ReferenceRowShownForProbe,
                            "…ajouté : il devient une puce et sort de la liste (" + worldDialog.ChipCountForProbe + " puce, " + worldDialog.AvailableCountForProbe + " dans la liste)");
                        Check(!worldDialog.NoCalendarNoticeForProbe, "…et le bandeau « aucun calendrier » s'efface");
                        // — 15/11 : le calculateur de circonférence.
                        Check(!worldDialog.UseFactorShownForProbe, "le calculateur de circonférence, vide : pas de bouton");
                        worldDialog.SetFactorForProbe("1,2");
                        await Settle();
                        Check(plain(worldDialog.FactorEchoForProbe).Contains("48 090 km") && worldDialog.UseFactorShownForProbe, "1,2 fois la Terre : 48 090 km (" + plain(worldDialog.FactorEchoForProbe) + ")");
                        worldDialog.UseFactorForProbe();
                        await Settle();
                        Check(worldDialog.CircumferenceForProbe == "48090" && plain(worldDialog.FactsForProbe()[0]).Contains("Rayon : 7 654 km"), "« Utiliser cette circonférence » remplit le champ, et les faits suivent (" + plain(worldDialog.FactsForProbe()[0]) + ")");
                        worldDialog.SetFactorForProbe("beaucoup");
                        await Settle();
                        Check(!worldDialog.UseFactorShownForProbe && worldDialog.ProblemForProbe == null, "un facteur illisible : pas de bouton, et la fenêtre n'en fait pas une erreur");
                        worldDialog.SetFactorForProbe("");
                        // — 15/11 : le calendrier de référence se choisit dès qu'il y en a deux.
                        worldDialog.CheckSystemForProbe(1, true);
                        await Settle();
                        Check(worldDialog.ReferenceRowShownForProbe && worldDialog.ReferenceNameForProbe == view.System.Name, "deux calendriers dans le monde : l'onglet Saisons propose celui où compter les jours ; le premier ajouté par défaut");
                        worldDialog.FourSeasonsForProbe();
                        await Settle();
                        Check(worldDialog.SeasonDayForProbe(0) == "78" && worldDialog.SeasonDayForProbe(1) == "168", "« Quatre saisons égales » dans le Calendrier des Marées (360 jours) : notre printemps rapporté au jour 78, puis 168 (" + worldDialog.SeasonDayForProbe(0) + ", " + worldDialog.SeasonDayForProbe(1) + ")");
                        var moonBefore = worldDialog.MoonFullForProbe(0);
                        worldDialog.SetReferenceForProbe(1);
                        await Settle();
                        Check(worldDialog.ReferenceNameForProbe == TimeSystem.GregorianName && worldDialog.SeasonEchoForProbe(0) == "→ 19/03" && worldDialog.MoonFullForProbe(0) != moonBefore,
                            "le calendrier de notre monde choisi : les jours se lisent chez lui (jour 78 " + worldDialog.SeasonEchoForProbe(0) + "), la pleine lune se réécrit (" + moonBefore + " → " + worldDialog.MoonFullForProbe(0) + ")");
                        worldDialog.FourSeasonsForProbe();
                        await Settle();
                        Check(worldDialog.SeasonDayForProbe(0) == "79" && worldDialog.SeasonEchoForProbe(0) == "→ 20/03" && worldDialog.SeasonDayForProbe(3) == "353",
                            "…et « Quatre saisons égales » y commence le 20/03 (jour/numéro du mois, 16/11), comme chez nous (" + worldDialog.SeasonDayForProbe(0) + " " + worldDialog.SeasonEchoForProbe(0) + ")");
                        worldDialog.ShowTabForProbe(1);
                        await Settle();
                        Shot(worldDialog, "astrolabe-6-monde-reference.png");
                        worldDialog.ShowTabForProbe(0);
                        worldDialog.CheckSystemForProbe(1, false);
                        await Settle();
                        Check(worldDialog.ChipCountForProbe == 1 && worldDialog.AvailableCountForProbe == 1 && worldDialog.ReferenceNameForProbe == view.System.Name && !worldDialog.ReferenceRowShownForProbe,
                            "la croix d'une puce : le calendrier retourne dans la liste, la référence revient au calendrier restant");
                        worldDialog.ClearSkyForProbe(); // la suite part d'un ciel vide : ses saisons, ses lunes à elle
                        worldDialog.SetSizeForProbe("40 075", "23,4");
                        await Settle();
                        var facts = worldDialog.FactsForProbe().ConvertAll(delegate(string f) { return plain(f); });
                        Check(facts.Count == 6 && facts[0].Contains("Rayon : 6 378 km") && facts[2].Contains("le jour en compte 20") && facts[2].Contains("2 004 km") && facts[4].Contains("Tropiques à 23,4°"),
                            "la taille du monde : rayon, horizon, heure de soleil (dans les heures du calendrier), tropiques (" + (facts.Count > 0 ? facts[0] : "-") + ")");
                        Check(worldDialog.FactGroupsForProbe == 5 && worldDialog.FactTilesForProbe == 15, "la taille se lit en groupes de tuiles : cinq groupes, quinze faits (" + worldDialog.FactGroupsForProbe + ", " + worldDialog.FactTilesForProbe + ")");
                        Shot(worldDialog, "astrolabe-1-monde-taille.png");
                        worldDialog.SetSizeForProbe("beaucoup", "23,4");
                        await Settle();
                        Check(worldDialog.ProblemForProbe != null, "une circonférence illisible est signalée");
                        worldDialog.SetSizeForProbe("40 075", "23,4");
                        worldDialog.FourSeasonsForProbe();
                        await Settle();
                        Check(worldDialog.SeasonRowsForProbe == 4 && worldDialog.SeasonEchoForProbe(0) == "→ 06/03", "« Quatre saisons égales » : la première commence le jour 78, dit dans le calendrier (" + worldDialog.SeasonEchoForProbe(0) + ")");
                        worldDialog.SetSolarYearForProbe("360,25");
                        await Settle();
                        Check(worldDialog.DriftForProbe.Contains("plus longue") && worldDialog.DriftForProbe.Contains("plus tôt"), "une durée réelle de l'année : la dérive du calendrier est dite (" + worldDialog.DriftForProbe + ")");
                        worldDialog.ShowTabForProbe(1);
                        await Settle();
                        Shot(worldDialog, "astrolabe-2-monde-saisons.png");
                        // — 16/11 : le détail des saisons, la moyenne équivalente, le glissement expliqué et corrigé.
                        Check(plain(worldDialog.SeasonDetailForProbe(0)).Contains("90 jours") && plain(worldDialog.SeasonDetailForProbe(0)).Contains("25 % de l'année") && plain(worldDialog.SeasonEvenForProbe).Contains("Moyenne équivalente : 90,1 jours"),
                            "sous chaque saison, sa durée et sa part de l'année ; au-dessus, la moyenne équivalente (" + plain(worldDialog.SeasonDetailForProbe(0)) + " — " + plain(worldDialog.SeasonEvenForProbe) + ")");
                        Check(worldDialog.FixDriftShownForProbe && plain(worldDialog.DriftForProbe).Contains("Cause : ") && plain(worldDialog.DriftForProbe).Contains("Écart après 10 ans"), "le glissement est expliqué : sa cause, l'écart après 10, 100 et 1 000 ans");
                        worldDialog.FixDriftForProbe();
                        await Settle();
                        Check(worldDialog.SolarYearForProbe == "" && !worldDialog.FixDriftShownForProbe && worldDialog.DriftForProbe.StartsWith("Aucun glissement") && plain(worldDialog.SeasonEvenForProbe).Contains("Moyenne équivalente : 90 jours"),
                            "« Supprimer le glissement » : l'année réelle redevient celle du calendrier, plus de glissement");
                        worldDialog.AddMoonForProbe("Sélène", "30", "1 Aubemer E3.1");
                        worldDialog.AddMoonForProbe("Nyx", "45", "1 Aubemer E3.1");
                        await Settle();
                        Check(plain(worldDialog.MoonsEchoForProbe).Contains("Sélène : pleine lune suivante le 31 Aubemer E3.1") && plain(worldDialog.MoonsEchoForProbe).Contains("Toutes pleines ensemble") && plain(worldDialog.MoonsEchoForProbe).Contains("90 jours plus tard"),
                            "deux lunes de 30 et 45 jours : la pleine lune suivante, et leur conjonction tous les 90 jours (" + plain(worldDialog.MoonsEchoForProbe).Replace("\n", " / ") + ")");
                        // — 16/11 : l'orbite et les éclipses d'une lune, ce que le ciel déclenche.
                        Check(worldDialog.MoonOrbitChoicesForProbe(0).Count == 2 && worldDialog.MoonOrbitChoicesForProbe(0)[0] == "Orbite le monde" && worldDialog.MoonOrbitChoicesForProbe(0)[1] == "Orbite Nyx", "l'orbite d'une lune : le monde, ou une autre lune");
                        Check(worldDialog.MoonBehaviorsForProbe.Contains("2 lunes dans le ciel") && worldDialog.MoonBehaviorsForProbe.Contains("Sélène : des saisons d'éclipses") && worldDialog.MoonBehaviorsForProbe.Contains("lune rousse"),
                            "ce que les lunes déclenchent est dit : deux lunes, des saisons d'éclipses, la prochaine lune rousse (" + worldDialog.MoonBehaviorsForProbe + ")");
                        worldDialog.SetMoonEclipsesForProbe(0, 1);
                        await Settle();
                        Check(worldDialog.MoonBehaviorsForProbe.Contains("Sélène : une éclipse à chaque lunaison"), "…« À chaque lunaison » : chaque pleine lune est une lune rousse");
                        worldDialog.SetMoonOrbitForProbe(1, 1);
                        await Settle();
                        Check(worldDialog.MoonBehaviorsForProbe.Contains("Nyx : lune de Sélène") && !worldDialog.MoonEclipsesEnabledForProbe(1) && plain(worldDialog.MoonsEchoForProbe).Contains("Nyx : prochain passage devant Sélène"),
                            "…Nyx autour de Sélène : une lune de lune, sans éclipse à elle, ses passages datés");
                        worldDialog.SetMoonOrbitForProbe(1, 0);
                        worldDialog.SetMoonEclipsesForProbe(0, 0);
                        await Settle();
                        worldDialog.ShowTabForProbe(3);
                        await Settle();
                        Shot(worldDialog, "astrolabe-3-monde-lunes.png");
                        // — 15/11 : d'autres systèmes planétaires — un compagnon qui fait le tour du ciel, un jumeau.
                        worldDialog.AddSunForProbe("Brasier", "360", "1 Aubemer E3.1");
                        worldDialog.AddSunForProbe("Jumeau", "", "");
                        await Settle();
                        var sunsEcho = plain(worldDialog.SunsEchoForProbe);
                        Check(worldDialog.SunRowsForProbe == 3 && sunsEcho.Contains("Brasier : au plus haut à minuit le 1 Aubemer E3.1") && sunsEcho.Contains("nuits claires pendant environ 90 jours") && sunsEcho.Contains("de retour le 1 Aubemer E3.2"),
                            "un soleil compagnon de 360 jours : ses nuits claires, son retour un an plus tard (" + sunsEcho.Replace("\n", " / ") + ")");
                        Check(sunsEcho.Contains("Jumeau se lève et se couche avec Soleil"), "un compagnon sans période partage le ciel du premier soleil");
                        // — 16/11 : l'orbite d'un soleil — centrique, ou autour d'un autre.
                        Check(worldDialog.SunOrbitChoicesForProbe(1).Count == 3 && worldDialog.SunOrbitChoicesForProbe(1)[0].StartsWith("Centrique") && worldDialog.SunOrbitChoicesForProbe(1)[1] == "Orbite Soleil" && worldDialog.SunOrbitChoicesForProbe(1)[2] == "Orbite Jumeau",
                            "l'orbite d'un soleil : « Centrique », ou « Orbite {autre soleil} » (" + string.Join(" | ", worldDialog.SunOrbitChoicesForProbe(1).ToArray()) + ")");
                        Check(worldDialog.SunFieldsShownForProbe(1) && !worldDialog.SunFieldsShownForProbe(0) && worldDialog.SunRoleForProbe(0) == "Fait le jour et les saisons." && worldDialog.SunRoleForProbe(2).StartsWith("Au centre du système avec Soleil"),
                            "un soleil qui orbite montre sa période et sa date ; un centrique dit son rôle");
                        Check(worldDialog.SunBehaviorsForProbe.Contains("Brasier tourne autour de Soleil") && worldDialog.SunBehaviorsForProbe.Contains("Étoile double au centre") && worldDialog.SunBehaviorsForProbe.Contains("Trois soleils ou plus"),
                            "ce que les soleils déclenchent est dit (" + worldDialog.SunBehaviorsForProbe + ")");
                        worldDialog.SetSunOrbitForProbe(0, 1); // Soleil autour de Brasier, qui tourne autour de Soleil
                        await Settle();
                        Check(worldDialog.ProblemForProbe != null && worldDialog.ProblemForProbe.Contains("tourner autour de lui-même"), "deux soleils l'un autour de l'autre : la boucle est refusée (" + worldDialog.ProblemForProbe + ")");
                        worldDialog.SetSunOrbitForProbe(0, 0);
                        await Settle();
                        Check(worldDialog.ProblemForProbe == null, "…Soleil redevenu centrique : plus de problème");
                        // — 16/11 soir : l'orbite rapprochée (le cas d'Ehnmir), la taille des soleils, les éclipses solaires pures.
                        Check(worldDialog.SunPlacementForProbe(1) == 1 && worldDialog.SunWordsForProbe(1).StartsWith("Tour du ciel en"), "Brasier est en orbite lointaine : il fait le tour du ciel");
                        worldDialog.SetSunPlacementForProbe(1, true);
                        await Settle();
                        Check(worldDialog.SunBehaviorsForProbe.Contains("Brasier : orbite rapprochée autour de Soleil") && worldDialog.SunBehaviorsForProbe.Contains("les nuits restent noires") && !worldDialog.SunBehaviorsForProbe.Contains("Nuits claires")
                            && worldDialog.SunWordsForProbe(1).StartsWith("Tour autour de son soleil en") && plain(worldDialog.SunsEchoForProbe).Contains("Brasier : devant Soleil le 1 Aubemer E3.1"),
                            "placé en orbite rapprochée : plus de nuits claires, des éclipses solaires pures datées (" + plain(worldDialog.SunsEchoForProbe).Replace("\n", " / ") + ")");
                        Check(string.Join(" | ", worldDialog.BodiesForProbe().ToArray()) == "0 Soleil | 0 Jumeau | 1 Brasier | 2 Nouveau monde", "le placement stellaire : 0 les soleils centriques, 1 Brasier, 2 le monde (" + string.Join(" | ", worldDialog.BodiesForProbe().ToArray()) + ")");
                        Check(worldDialog.SunBehaviorsForProbe.Contains("éclipse solaire pure totale"), "deux soleils de même taille : le compagnon cache son soleil en entier");
                        worldDialog.SetSunSizeForProbe(1, "0,5");
                        await Settle();
                        Check(worldDialog.SunBehaviorsForProbe.Contains("annulaire, 25 % du disque"), "…moitié moins large : l'éclipse devient annulaire, un quart du disque caché");
                        // — 16/11 soir : le Planétarium — une planète voisine, l'ordre des astres, la vue des orbites.
                        worldDialog.AddPlanetForProbe("Vesper", "120", "1 Aubemer E3.1");
                        await Settle();
                        Check(worldDialog.BodyRowsForProbe == 5 && worldDialog.BodiesForProbe()[4] == "3 Vesper" && worldDialog.ProblemForProbe == null, "une planète voisine s'ajoute au bout du système, sans calendrier (" + string.Join(" | ", worldDialog.BodiesForProbe().ToArray()) + ")");
                        worldDialog.MoveBodyForProbe(3, -1);
                        await Settle();
                        Check(worldDialog.BodiesForProbe()[3] == "2 Vesper" && worldDialog.BodiesForProbe()[4] == "3 Nouveau monde" && worldDialog.SunPlacementForProbe(1) == 0, "…montée d'un rang : elle passe en deçà du monde ; Brasier reste en orbite rapprochée");
                        worldDialog.ShowTabForProbe(4);
                        await Settle();
                        var drawn = worldDialog.PlanetariumForProbe.BodiesForProbe();
                        Check(drawn.Count == 7 && drawn[0].StartsWith("Soleil@") && drawn.Exists(delegate(string b) { return b.StartsWith("Vesper@"); }) && drawn.Exists(delegate(string b) { return b.StartsWith("Sélène@"); }),
                            "le planétarium dessine les soleils, le compagnon, la planète, le monde et ses lunes (" + string.Join(" ", drawn.ToArray()) + ")");
                        Check(worldDialog.PlanetDateForProbe.StartsWith("1 Aubemer E3.1") && worldDialog.PlanetNotesForProbe.Contains("Éclipse solaire pure : Brasier passe devant Soleil et cache 25 % de son disque (annulaire)") && worldDialog.PlanetYearForProbe == 360,
                            "…ouvert sur l'année des dates saisies, il dit ce que le ciel y fait (" + worldDialog.PlanetDateForProbe + " — " + worldDialog.PlanetNotesForProbe.Replace("\n", " / ") + ")");
                        Shot(worldDialog, "astrolabe-12-planetarium.png");
                        worldDialog.SetPlanetDayForProbe(90);
                        await Settle();
                        Check(worldDialog.PlanetDateForProbe.StartsWith("19 Hautes-Eaux E3.1") && worldDialog.PlanetariumForProbe.DayForProbe > 0, "le curseur avance le jour montré (" + worldDialog.PlanetDateForProbe + ")");
                        worldDialog.SetPlanetDayForProbe(0);
                        worldDialog.ShowTabForProbe(2);
                        await Settle();
                        Shot(worldDialog, "astrolabe-7-monde-soleils.png");
                        // — 16/11 : les phénomènes personnalisés.
                        worldDialog.AddPhenomenonForProbe("Comète de Vaire", "90", "1 Aubemer E3.1");
                        await Settle();
                        Check(worldDialog.PhenomenonRowsForProbe == 1 && plain(worldDialog.PhenomenaEchoForProbe).Contains("Comète de Vaire : passage suivant le 19 Hautes-Eaux E3.1"), "un phénomène personnalisé : son prochain passage est daté (" + plain(worldDialog.PhenomenaEchoForProbe) + ")");
                        worldDialog.ShowTabForProbe(5);
                        await Settle();
                        Shot(worldDialog, "astrolabe-9-monde-phenomenes.png");
                        worldDialog.ShowTabForProbe(2);
                        worldDialog.AddSunForProbe("Faux", "dix", "");
                        await Settle();
                        Check(worldDialog.ProblemForProbe != null && worldDialog.ProblemForProbe.Contains("période d'un soleil"), "une période de soleil illisible est signalée (" + worldDialog.ProblemForProbe + ")");
                        worldDialog.AddMoonForProbe("Fausse", "30", "le jour d'après");
                        await Settle();
                        Check(worldDialog.ProblemForProbe != null && worldDialog.ProblemForProbe.Contains("Fausse"), "une date de pleine lune illisible est signalée (" + worldDialog.ProblemForProbe + ")");
                        worldDialog.CancelForProbe();
                        Check(await worldTask == null && project.Worlds.Count == 0, "annulé : aucun monde créé");

                        // Le même monde, validé cette fois.
                        worldTask = WorldDialog.Edit(shell, project, shell.NewWorldDraftForProbe(), true);
                        await Settle();
                        worldDialog = OpenWindow<WorldDialog>();
                        worldDialog.CheckSystemForProbe(0, true);
                        worldDialog.ClearSkyForProbe();
                        worldDialog.SetSizeForProbe("40 075", "23,4");
                        worldDialog.SetSolarYearForProbe("");
                        worldDialog.FourSeasonsForProbe();
                        worldDialog.AddMoonForProbe("Sélène", "30", "1 Aubemer E3.1");
                        worldDialog.AddMoonForProbe("Nyx", "45", "1 Aubemer E3.1");
                        worldDialog.AddSunForProbe("Brasier", "360", "1 Aubemer E3.1");
                        worldDialog.AddPhenomenonForProbe("Comète de Vaire", "90", "1 Aubemer E3.1");
                        await Settle();
                        worldDialog.AcceptForProbe();
                        choice = await worldTask;
                    }
                    Check(choice != null && choice.SystemIds.Count == 1 && choice.World.Seasons.Count == 4 && choice.World.Moons.Count == 2, "validé : le monde, ses quatre saisons, ses deux lunes, son calendrier");
                    Check(choice != null && choice.World.Suns.Count == 2 && choice.World.Suns[1].Period == 360 && choice.World.Suns[1].OrbitId == choice.World.Suns[0].Id && choice.World.Phenomena.Count == 1 && choice.World.ReferenceSystemId == view.System.Id, "…ses deux soleils, et son calendrier de référence");
                    if (choice != null)
                    {
                        shell.ApplyWorldForProbe(null, choice);
                        await Settle();
                        Check(project.Worlds.Count == 1 && view.System.WorldId == choice.World.Id && view.InspectorHasTagForProbe("timeline-world"), "le calendrier de la frise vit dans le monde ; le Général de la frise le dit");
                        hubNow.Load(project);
                        Check(hubNow.WorldCardsForProbe == 1, "l'Astrolabe a la tuile du monde");
                        var calendar = view.CalendarForProbe;
                        TimePoint first;
                        view.System.TryParse("1 Aubemer E3.1", out first);
                        view.SetCalendarMode(true);
                        view.GoTo(first);
                        await Settle();
                        Check(calendar.SubtitleForProbe.EndsWith("· Hiver") && calendar.DayHasSeasonForProbe(1), "le calendrier dit la saison du mois (l'hiver, la dernière de l'année, se poursuit au début), chaque case porte son liseré (" + calendar.SubtitleForProbe + ")");
                        Check(calendar.SunsOfDayForProbe(1) == 1 && calendar.SunsOfDayForProbe(2) == 0, "1 Aubemer E3.1 : le soleil compagnon culmine à minuit, son disque est dans la case ; le 2, plus rien");
                        Check(calendar.MoonsOfDayForProbe(1).Count == 2 && calendar.MoonsOfDayForProbe(1).TrueForAll(delegate(int phase) { return phase == Astro.Full; }), "1 Aubemer E3.1 : les deux lunes sont pleines");
                        Check(calendar.MoonsOfDayForProbe(16).Count == 1 && calendar.MoonsOfDayForProbe(16)[0] == Astro.New && calendar.MoonsOfDayForProbe(2).Count == 0, "le 16 : la nouvelle lune de Sélène ; le 2 : rien");
                        Check(calendar.MoonsOfDayForProbe(31).Contains(Astro.Full), "le 31 : Sélène de nouveau pleine");
                        // — 16/11 : l'infobulle d'une lune, la pastille de la saison.
                        var moonTip = calendar.SkyTipForProbe(1) ?? "";
                        Check(moonTip.StartsWith("Sélène : pleine lune") && moonTip.Contains("Précédente : ") && moonTip.Contains("Prochaine : 31/01/E3.1"), "l'infobulle d'une lune : sa phase, la précédente, la prochaine en notation abrégée (" + moonTip.Replace("\n", " / ") + ")");
                        Check((calendar.SkyTipForProbe(16) ?? "").StartsWith("Sélène : nouvelle lune") && (calendar.SkyTipForProbe(16) ?? "").Contains("Prochaine : 10/02/E3.1"), "…celle du 16 dit la nouvelle lune, la prochaine le 10 du mois suivant (" + (calendar.SkyTipForProbe(16) ?? "").Replace("\n", " / ") + ")");
                        Check(calendar.SeasonDotsForProbe == 1, "la saison du mois a sa pastille de couleur à côté de son nom");
                        Shot(view, "astrolabe-4-calendrier-saisons-lunes.png");
                        // — 16/11 : l'infobulle d'un jour, les étoiles du ciel, la ligne Mode / Types.
                        Check(calendar.DayTipForProbe(1) == "01/01/E3.1" && calendar.DayTipForProbe(16) == "16/01/E3.1", "survoler la case d'un jour donne sa date abrégée (" + calendar.DayTipForProbe(1) + ")");
                        var stars = string.Join(" / ", calendar.StarTipsForProbe(1).ToArray()).Replace("\n", " / ");
                        Check(calendar.StarTipsForProbe(1).Count == 1 && stars.Contains("Sélène : éclipse totale de lune (lune rousse)") && stars.Contains("Toutes les lunes sont pleines ensemble") && stars.Contains("Comète de Vaire"),
                            "le 1er Aubemer : une étoile dit tout ce que le ciel fait — lunes rousses, lunes pleines ensemble, la comète (" + stars + ")");
                        Check(calendar.StarTipsForProbe(2).Count == 0, "…le 2 : rien de particulier, pas d'étoile");
                        Check(calendar.SkyGlyphBoxForProbe(1) >= 19, "un glyphe du ciel répond sur toute sa case de 19 pixels, plus seulement sur son dessin (16/11 soir) (" + calendar.SkyGlyphBoxForProbe(1) + ")");
                        // 2.0.0 (21/12, Rémi) : plus de ligne de pastilles — un bouton « Filtres » qui déroule des cases à cocher.
                        Check(view.TypesLabelForProbe == "Filtres" && view.FilterBoxesForProbe() >= 2 && !view.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Any(delegate(Avalonia.Controls.Primitives.ToggleButton b) { return Equals(b.Tag, "timeline-filter"); }),
                            "les filtres : un bouton « Filtres » qui déroule une case à cocher par type, plus aucune pastille dans la barre (" + view.TypesLabelForProbe + ", " + view.FilterBoxesForProbe() + " types)");
                        view.OpenFiltersForProbe();
                        await Settle();
                        Check(view.DropOpenForProbe, "…le menu déroulant s'ouvre sous le bouton");
                        view.CloseDropForProbe();
                        await Settle();
                        Check(!view.DropOpenForProbe && view.RailHasActionsForProbe && !view.GetVisualDescendants().OfType<Button>().Any(delegate(Button b) { return Equals(b.Tag, "timeline-extent") || Equals(b.Tag, "timeline-parallel") || Equals(b.Tag, "timeline-zoom-fit"); }),
                            "« Étendue… » et « Parallélisme » sont dans le Général du rail, le zoom dans la barre d'état : plus rien de cela dans la barre du haut");
                        var typesBefore = view.TypesLabelForProbe;
                        view.ToggleTypeForProbe(0);
                        await Settle();
                        Check(view.TypesLabelForProbe != typesBefore, "un type masqué : le bouton « Filtres » le compte (" + typesBefore + " → " + view.TypesLabelForProbe + ")");
                        view.ShowAllTypesForProbe();
                        await Settle();
                        Check(view.TypesLabelForProbe == typesBefore, "…« Tout montrer » les ramène tous");
                        calendar.SetYearModeForProbe(true);
                        await Settle();
                        Check(calendar.SeasonDotsForProbe == 5 && calendar.SubtitleForProbe.Contains("Hiver → Printemps → Été → Automne → Hiver"), "en vue d'année, la légende suit les saisons de toute l'année (" + calendar.SubtitleForProbe + ")");
                        Shot(view, "astrolabe-8-calendrier-annee-saisons.png");
                        calendar.SetYearModeForProbe(false);
                        await Settle();
                        calendar.ShiftMonthForProbe(2);
                        await Settle();
                        Check(calendar.SubtitleForProbe.Contains("Hiver → Printemps") && calendar.SeasonDotsForProbe == 2, "un mois à cheval sur deux saisons le dit, chacune avec sa pastille (" + calendar.SubtitleForProbe + ")");
                        view.SetCalendarMode(false);
                        await Settle();
                        // Le Calculateur dit aussi le ciel du jour.
                        view.RequestCalculatorForProbe(first);
                        await Settle();
                        var sky = shell.CalculatorPanelForProbe;
                        sky.SetSumForProbe("1 Aubemer E3.1", false, "", "", "", "15");
                        await Settle();
                        Check(sky.SumDetailForProbe.Contains("Hiver") && sky.SumDetailForProbe.Contains("Brasier : nuits claires") && sky.SumDetailForProbe.Contains("Sélène : nouvelle lune"), "le Calculateur dit la saison, le soleil compagnon et les lunes du jour trouvé (" + sky.SumDetailForProbe + ")");
                        shell.PinCalculatorForProbe(false);
                        shell.CloseCalculatorForProbe();
                        await Settle();
                        // Ctrl+Z rend le projet sans monde.
                        Check(shell.UndoForProbe() && project.Worlds.Count == 0 && view.System.WorldId == null, "Ctrl+Z : le monde s'en va, le calendrier est délié");
                        await Settle();
                        Check(!view.InspectorHasTagForProbe("timeline-world"), "…et le Général de la frise ne le dit plus");
                    }
                }

                // — Un onglet d'ère.
                view.SelectTabForProbe(2);
                await Settle();
                Check(view.TabForProbe == 2 && view.PlacedCountForProbe == 6, "l'onglet de la troisième ère : ses six briques (" + view.PlacedCountForProbe + ")");
                Check(view.ViewStartForProbe > 1998.5 && view.ViewStartForProbe <= 2000 && view.ViewEndForProbe >= 2034 && view.ViewEndForProbe < 2035.5,
                    "…l'ère seule occupe toute la frise, de son début à sa fin (" + view.ViewStartForProbe.ToString("0.##") + " → " + view.ViewEndForProbe.ToString("0.##") + ")");
                view.ZoomForProbe(0.2);
                await Settle();
                Check(view.ViewStartForProbe > 1998.5 && view.ViewStartForProbe <= 2000 && view.ViewEndForProbe >= 2034 && view.ViewEndForProbe < 2035.5, "…et dézoomer n'y fait pas entrer les autres ères (" + view.ViewStartForProbe.ToString("0.##") + " → " + view.ViewEndForProbe.ToString("0.##") + ")");
                view.ZoomForProbe(8);
                await Settle();
                Check(view.ViewStartForProbe > 1999.2 && view.ViewEndForProbe < 2034.8 && view.ViewEndForProbe - view.ViewStartForProbe < 6, "…mais on peut y sur-zoomer (" + (view.ViewEndForProbe - view.ViewStartForProbe).ToString("0.#") + " ans à l'écran)");
                view.FitAll();
                await Settle();
                general = view.InspectorTextsForProbe();
                Check(general.Any(delegate(string s) { return s.StartsWith("Ère des Grandes Marées") && s.Contains("34 ans"); }), "…et le Général dit la durée de l'ère ouverte (34 ans, en cours)");
                Check(view.RulerLabelsForProbe().Count >= 3 && view.RulerLabelsForProbe().All(delegate(string l) { return l.Contains("E3."); }), "…la règle ne compte plus que dans cette ère (" + string.Join(", ", view.RulerLabelsForProbe().Take(6).ToArray()) + "…)");
                Shot(view, "frises-3-ere.png");
                view.SelectTabForProbe(-1);
                await Settle();

                // — Filtrer par type, zoomer, se déplacer par la minimap.
                view.ToggleTypeForProbe("type-3");
                await Settle();
                Check(view.PlacedCountForProbe == 14, "masquer le type « Personnage » retire sa brique (" + view.PlacedCountForProbe + ")");
                view.ToggleTypeForProbe("type-3");
                await Settle();
                Check(view.PlacedCountForProbe == 15, "…et le remontrer la rend");
                // — Lot 2 : les filtres « Naissance » et « Décès », l'escalier, la ligne de vie, pas d'infobulle.
                view.ToggleTypeForProbe(TimelineInfo.BirthTypeId);
                view.ToggleTypeForProbe(TimelineInfo.DeathTypeId);
                await Settle();
                Check(view.PlacedCountForProbe == 12, "masquer « Naissance » et « Décès » retire les trois briques nées des fiches (" + view.PlacedCountForProbe + ")");
                view.ToggleTypeForProbe(TimelineInfo.BirthTypeId);
                view.ToggleTypeForProbe(TimelineInfo.DeathTypeId);
                await Settle();
                Check(!view.SurfaceHasTipForProbe, "survoler la frise ne pose aucune infobulle");
                var lanes = view.LanesForProbe();
                var stairs = true;
                var previousLane = -1;
                foreach (var lane in lanes)
                {
                    if (lane.Key.EndsWith(":deces")) continue; // un décès se pose sur la ligne de sa naissance
                    if (lane.Value != 0 && lane.Value <= previousLane) stairs = false;
                    previousLane = lane.Value;
                }
                Check(stairs && lanes.Any(delegate(KeyValuePair<string, int> l) { return l.Value >= 3; }), "les briques qui se gênent descendent en escalier, de la plus ancienne à la plus récente (" + string.Join(" ", lanes.Select(delegate(KeyValuePair<string, int> l) { return l.Value.ToString(); }).ToArray()) + ")");
                var maraboutItem = project.AllItems().FirstOrDefault(delegate(BinderItem i) { return i.Kind == ItemKind.Sheet && i.Title == "Le marabout"; });
                var bornLane = lanes.Where(delegate(KeyValuePair<string, int> l) { return l.Key == "vie:" + maraboutItem.Id + ":naissance"; }).Select(delegate(KeyValuePair<string, int> l) { return l.Value; }).DefaultIfEmpty(-1).First();
                var diedLane = lanes.Where(delegate(KeyValuePair<string, int> l) { return l.Key == "vie:" + maraboutItem.Id + ":deces"; }).Select(delegate(KeyValuePair<string, int> l) { return l.Value; }).DefaultIfEmpty(-2).First();
                Check(bornLane >= 0 && bornLane == diedLane, "le décès du marabout est sur la ligne de sa naissance (couloir " + bornLane + ")");
                // — Le cadre de l'événement choisi, puis une suppression défaite par Ctrl+Z.
                var lighthouse = timeline.Timeline.Events.Find(delegate(TimelineEvent e) { return e.Title == "Le premier phare"; });
                view.SelectForProbe(lighthouse.Id);
                await Settle();
                Check(view.InspectorHasTagForProbe("timeline-selected-card"), "Général du rail : l'événement choisi est dans un cadre arrondi");
                Shot(view.Inspector, "frises-13-rail-evenement-choisi.png");
                view.DeleteSelectedForProbe();
                await Settle();
                Check(view.PlacedCountForProbe == 14 && timeline.Timeline.Events.Count == 11, "retirer une brique : quatorze à l'écran");
                shell.HistoryForProbe.Undo();
                await Settle();
                Check(view.PlacedCountForProbe == 15 && timeline.Timeline.Events.Exists(delegate(TimelineEvent e) { return e.Title == "Le premier phare"; }), "Ctrl+Z la rend");
                // — Renommer la frise : son écran suit tout de suite.
                shell.HistoryForProbe.Run(new Marabook.History.RenameItemAction(timeline, "Annales du Littoral", project));
                await Settle();
                Check(view.TitleForProbe == "Annales du Littoral", "frise renommée : le titre de son écran suit (" + view.TitleForProbe + ")");
                Check(view.PlacedCountForProbe == 15, "…et les naissances liées suivent le nouveau nom");
                shell.HistoryForProbe.Undo();
                await Settle();
                Check(view.TitleForProbe == TimelineSamples.TimelineTitle, "…et revient avec Ctrl+Z");
                view.FitAll();
                await Settle();
                Shot(view, "frises-14-escalier-et-vies.png");
                var scale = view.ScaleForProbe;
                view.ZoomForProbe(6);
                await Settle();
                Check(view.ScaleForProbe > scale * 5.9, "le zoom grossit l'axe (× " + (view.ScaleForProbe / scale).ToString("0.0") + ")");
                var before = view.ViewStartForProbe;
                view.MinimapClickForProbe(0.97);
                await Settle();
                Check(view.ViewStartForProbe > before + 100, "cliquer dans la minimap déplace la vue (de " + before.ToString("0") + " à " + view.ViewStartForProbe.ToString("0") + ")");
                Shot(view, "frises-4-zoom-minimap.png");

                // — La fenêtre d'une brique : l'assignation en deux temps.
                var draft = new TimelineEvent { Start = new TimePoint(2029), TypeId = "type-4" };
                var eventTask = TimelineEventDialog.Ask(shell, project, view.System, timeline.Timeline, draft, true);
                await Settle();
                var eventDialog = OpenWindow<TimelineEventDialog>();
                Check(eventDialog != null, "la fenêtre d'un nouvel événement s'ouvre");
                if (eventDialog != null)
                {
                    Check(eventDialog.LinkKindCountForProbe == 7 && eventDialog.LinkItemEnabledForProbe && eventDialog.LinkSearchEditableForProbe, "relier : un champ où taper le nom, et la sorte pour réduire la liste (tout, fiche, écrit, livre, plan, carte, document)");
                    var keira = FirstTitled(project, "Keira");
                    eventDialog.SetLinkForProbe(TimelineLinks.Sheet, keira == null ? null : keira.Id);
                    await Settle();
                    Check(eventDialog.LinkItemEnabledForProbe && eventDialog.LinkItemCountForProbe == TimelineLinks.ItemsOf(project, TimelineLinks.Sheet).Count,
                        "la sorte « Fiche » ne propose que les fiches (" + eventDialog.LinkItemCountForProbe + ")");
                    eventDialog.FillForProbe("Le départ (sonde)", "n'importe quoi", null);
                    eventDialog.AcceptForProbe();
                    await Settle();
                    Check(eventDialog.IsVisible && eventDialog.ProblemShownForProbe, "une date illisible est refusée, la fenêtre reste");
                    eventDialog.FillForProbe("Le départ (sonde)", "5 Brisants E3.30", "9 Brisants E3.30");
                    await Settle();
                    Shot(eventDialog, "frises-5-evenement.png");
                    eventDialog.AcceptForProbe();
                }
                var made = await eventTask;
                Check(made != null && !made.Deleted && made.Event.IsSpan && made.Event.Start.Day == 5 && made.Event.End.Day == 9
                    && made.Event.LinkKind == TimelineLinks.Sheet, "l'événement sur la durée est rendu : du 5 au 9 Brisants E3.30, assigné à une fiche");

                // — « Temporalité par segments ».
                var systemTask = TimeSystemDialog.Edit(shell, project, view.System, false);
                await Settle();
                var systemDialog = OpenWindow<TimeSystemDialog>();
                Check(systemDialog != null && (systemDialog.Title ?? "").StartsWith("Temporalité par segments"), "la fenêtre « Temporalité par segments » s'ouvre");
                if (systemDialog != null)
                {
                    Check(systemDialog.ExampleForProbe.Contains("E2.880") && systemDialog.ExampleForProbe.Contains("E1.800 puis E2.1"), "chaque segment repart de zéro : E1.800 puis E2.1 (" + systemDialog.ExampleForProbe + ")");
                    systemDialog.TryForProbe("12 Sel E3.8");
                    await Settle();
                    Check(systemDialog.TryEchoForProbe.Contains("Ère des Grandes Marées") && systemDialog.TryEchoForProbe.Contains("jusant") == false || systemDialog.TryEchoForProbe.Contains("12 Sel E3.8"), "« essayer une date » relit la notation (" + systemDialog.TryEchoForProbe + ")");
                    // Lot 3 (14/11) : la date d'exemple, le testeur encadré, l'an 0 des segments, les jours en pastilles.
                    Check(systemDialog.DateExampleForProbe.StartsWith("→ 12 ") && systemDialog.DateExampleForProbe.Contains("E2.880"), "sous la notation d'une date, une date d'exemple mise en forme (" + systemDialog.DateExampleForProbe + ")");
                    Check(systemDialog.TryBoxFramedForProbe, "le testeur de dates est dans un cadre aux bords arrondis");
                    // Lot 16 (17/11) : les onglets en colonne à gauche, les sections « outil » à l'icône du calculateur.
                    Check(systemDialog.ColumnTabsForProbe && systemDialog.Width >= 860, "la fenêtre d'une temporalité : ses onglets en colonne, à gauche, comme les Préférences — et elle s'est élargie (" + systemDialog.Width + " px)");
                    Check(systemDialog.ToolSectionsForProbe == 3 && !systemDialog.DialOpenForProbe, "trois sections « outil », teintées de bleu : Essayer une date, le Répartiteur, le Dessin du cadran — ce dernier devenu un accordéon, replié (" + systemDialog.ToolSectionsForProbe + ")");
                    Check(systemDialog.FoundationNoticeForProbe, "un système qui porte des frises : le bandeau « fondation » prévient que ses dates seront relues (16/11)");
                    Check(systemDialog.SegmentYearZeroEnabledForProbe, "découpé et chaque segment repart de zéro : la case « an 0 de chaque segment » est active");
                    systemDialog.SetSegmentYearZeroForProbe(true);
                    await Settle();
                    Check(systemDialog.ExampleForProbe.Contains("E1.800 puis E2.0"), "…cochée : E1.800 puis E2.0 (" + systemDialog.ExampleForProbe + ")");
                    systemDialog.TryForProbe("3 Sel E2.0");
                    await Settle();
                    Check(systemDialog.TryEchoForProbe.Contains("3 Sel E2.0"), "…et « E2.0 » se lit (" + systemDialog.TryEchoForProbe + ")");
                    systemDialog.SetSegmentYearZeroForProbe(false);
                    systemDialog.TryForProbe("12 Sel E3.8");
                    await Settle();
                    Check(systemDialog.DayRowsForProbe == 6 && systemDialog.PendingDayForProbe == "", "les six jours de la semaine sont une liste, la zone d'ajout est vide");
                    Check(!systemDialog.DayArrowEnabledForProbe(0, true) && systemDialog.DayArrowEnabledForProbe(0, false) && !systemDialog.DayArrowEnabledForProbe(5, false),
                        "le premier jour ne monte pas, le dernier ne descend pas");
                    systemDialog.TypeDayForProbe("septième");
                    await Settle();
                    Check(systemDialog.DayRowsForProbe == 6 && systemDialog.PendingDayForProbe == "septième", "un nom sans virgule reste dans la zone");
                    systemDialog.TypeDayForProbe("septième, huitième,");
                    await Settle();
                    Check(systemDialog.DayRowsForProbe == 8 && systemDialog.PendingDayForProbe == "" && systemDialog.DaysForProbe.EndsWith("|septième|huitième"),
                        "la virgule ajoute à la liste (deux d'un coup) et vide la zone (" + systemDialog.DaysForProbe + ")");
                    systemDialog.ClickDayArrowForProbe(7, true);
                    await Settle();
                    Check(systemDialog.DaysForProbe.EndsWith("|huitième|septième"), "la flèche haut monte le jour d'un rang (" + systemDialog.DaysForProbe + ")");
                    systemDialog.ClickDayArrowForProbe(0, false);
                    await Settle();
                    Check(systemDialog.DaysForProbe.StartsWith("flot|lunemer|"), "la flèche bas le descend (" + systemDialog.DaysForProbe + ")");
                    systemDialog.RemoveDayForProbe(7);
                    await Settle();
                    Check(systemDialog.DayRowsForProbe == 7 && systemDialog.DaysForProbe.EndsWith("|huitième"), "la croix efface le jour (" + systemDialog.DaysForProbe + ")");
                    // Répartir automatiquement : 5 semaines de 7 jours = 35 jours par mois.
                    Check(systemDialog.DistributeEnabledForProbe, "avec une semaine, « Répartir » est offert");
                    systemDialog.DistributeForProbe("5");
                    await Settle();
                    Check(systemDialog.MonthDaysForProbe == "35,35,35,35,35,35,35,35,35,35" && systemDialog.DistributeEchoForProbe.Contains("35 jours par mois") && systemDialog.DistributeEchoForProbe.Contains("350 par an"),
                        "« Répartir automatiquement les jours » : 5 semaines de 7 jours, 35 jours par mois (" + systemDialog.MonthDaysForProbe + " — " + systemDialog.DistributeEchoForProbe + ")");
                    systemDialog.ShowTabForProbe(1);
                    await Settle();
                    Shot(systemDialog, "frises-22-repartir-les-jours.png");
                    // — 16/11 : le Répartiteur (accordéon, trois méthodes), les bissextiles en cartes.
                    Check(!systemDialog.SpreadOpenForProbe, "le Répartiteur est replié dans son accordéon");
                    systemDialog.SpreadOpenForProbe = true;
                    systemDialog.SpreadForProbe(1, "365");
                    await Settle();
                    Check(systemDialog.MonthDaysForProbe == "36,37,36,37,36,37,36,37,36,37" && systemDialog.DistributeEchoForProbe.Contains("365 jours"),
                        "le Répartiteur, en bascule : 365 jours en dix mois, +0 j, +1 j, +0 j… (" + systemDialog.MonthDaysForProbe + " — " + systemDialog.DistributeEchoForProbe + ")");
                    systemDialog.SpreadForProbe(0, "363");
                    await Settle();
                    Check(systemDialog.MonthDaysForProbe == "36,36,36,37,36,36,37,36,36,37", "…uniformément : 363 jours, les trois jours de plus étalés sur l'année (" + systemDialog.MonthDaysForProbe + ")");
                    systemDialog.SpreadForProbe(0, "3");
                    await Settle();
                    Check(systemDialog.MonthDaysForProbe == "36,36,36,37,36,36,37,36,36,37" && !systemDialog.DistributeEnabledForProbe, "…moins d'un jour par mois : rien ne change, « Répartir » est grisé");
                    Shot(systemDialog, "astrolabe-10-repartiteur.png");
                    if (systemDialog.LeapCountForProbe > 0)
                        Check(systemDialog.LeapEchoForProbe(0).StartsWith("→ Bissextiles : les années ") && systemDialog.LeapRemoveAlignedForProbe(0),
                            "une règle de bissextile est une carte : ce qu'elle donne est dit dessous, sa croix reste en haut à droite (" + systemDialog.LeapEchoForProbe(0) + ")");
                    // — 16/11 soir : le quotient de répartition, et la répartition qui garde les proportions.
                    systemDialog.SpreadGapForProbe("2", "359");
                    await Settle();
                    Check(systemDialog.SpreadGapShownForProbe && systemDialog.MonthDaysForProbe == "35,37,35,37,35,37,35,37,35,36",
                        "le quotient de répartition, en bascule : 359 jours, deux jours d'écart entre mois courts et longs (" + systemDialog.MonthDaysForProbe + ")");
                    systemDialog.SpreadRatiosForProbe("718");
                    await Settle();
                    Check(!systemDialog.SpreadGapShownForProbe && systemDialog.MonthDaysForProbe == "70,74,70,74,70,74,70,74,70,72", "« En gardant les proportions actuelles » : le double de jours, chaque mois double (" + systemDialog.MonthDaysForProbe + ")");
                    systemDialog.DistributeForProbe("5"); // la suite repart des mois de 35 jours
                    await Settle();
                    systemDialog.ShowTabForProbe(2);
                    systemDialog.DialOpenForProbe = true;
                    await Settle();
                    Shot(systemDialog, "frises-19-semaine-liste.png");
                    // — 16/11 : le cadran de l'horloge et les secondes.
                    Check(systemDialog.ClockForProbe.StartsWith("20/50/60 ") && systemDialog.ClockForProbe.Replace(' ', ' ').Replace(' ', ' ').Contains("60 000 secondes"), "l'horloge : le cadran reprend les 20 heures et les 50 minutes du calendrier, et compte les secondes d'un jour (" + systemDialog.ClockForProbe.Replace("\n", " / ") + ")");
                    systemDialog.SetSecondsForProbe("80");
                    await Settle();
                    Check(systemDialog.ClockForProbe.StartsWith("20/50/80 ") && systemDialog.ClockForProbe.Replace(' ', ' ').Replace(' ', ' ').Contains("80 000 secondes"), "…des minutes de 80 secondes : le cadran et le compte suivent");
                    systemDialog.SetSecondsForProbe("60");
                    await Settle();
                    // — 16/11 soir : le dessin du cadran — tours, pas des chiffres, style, astuces.
                    Check(systemDialog.DialTurnChoicesForProbe == 3 && systemDialog.DialForProbe.StartsWith("1 tour(s), heures toutes les 2, minutes toutes les 5"),
                        "le cadran d'un jour de 20 heures : un, deux ou quatre tours ; au mieux, les chiffres tombent sur des diviseurs (" + systemDialog.DialForProbe + ")");
                    Check(systemDialog.DialTipsForProbe.Contains("20 heures se partagent en parts égales") && systemDialog.DialTipsForProbe.Contains("50 minutes"), "les astuces disent ce que 20 heures et 50 minutes permettent (" + systemDialog.DialTipsForProbe + ")");
                    systemDialog.SetDialForProbe(1, 0, 0, 1);
                    await Settle();
                    Check(systemDialog.DialForProbe.StartsWith("2 tour(s), heures toutes les 1,") && systemDialog.DialForProbe.EndsWith("style 1"), "deux tours par jour, en chiffres romains : dix heures au cadran (" + systemDialog.DialForProbe + ")");
                    Shot(systemDialog, "astrolabe-11-cadran.png");
                    systemDialog.SetHoursForProbe("23");
                    await Settle();
                    Check(systemDialog.DialTurnChoicesForProbe == 1 && systemDialog.DialTipsForProbe.Contains("23 heures est un nombre premier") && systemDialog.DialTipsForProbe.Contains("Avec 24 heures"),
                        "23 heures : un nombre premier, pas de cadran symétrique — et l'astuce propose 24 (" + systemDialog.DialTipsForProbe + ")");
                    systemDialog.SetHoursForProbe("20");
                    await Settle();
                    systemDialog.SetDialForProbe(0, 0, 0, 0);
                    await Settle();
                    systemDialog.SetSecondsForProbe("60");
                    await Settle();
                    systemDialog.ShowTabForProbe(0);
                    await Settle();
                    Shot(systemDialog, "frises-6-temporalite-par-segments.png");
                    systemDialog.SetCumulativeForProbe(true);
                    await Settle();
                    Check(!systemDialog.SegmentYearZeroEnabledForProbe, "années cumulatives : la case « an 0 de chaque segment » est grisée");
                    Check(systemDialog.ExampleForProbe.Contains("E1.800 puis E2.801"), "années cumulatives entre segments : E1.800 puis E2.801 (" + systemDialog.ExampleForProbe + ")");
                    systemDialog.SetCumulativeForProbe(false);
                    systemDialog.SetYearPatternForProbe("an {a}");
                    await Settle();
                    Check(systemDialog.ProblemShownForProbe, "une notation qui ne dit pas le segment est signalée");
                    systemDialog.CancelForProbe();
                }
                Check(await systemTask == null && view.System.YearPattern == "E{s}.{a}" && !view.System.Cumulative && view.System.WeekDays.Count == 6, "annuler laisse le système tel quel");

                // — Lot 3 : un système NEUF — pas de découpage, « Âge », A{s}-{a}.
                var draftTask = TimeSystemDialog.Edit(shell, project, TimeSystemDialog.Template(project), true);
                await Settle();
                var draftDialog = OpenWindow<TimeSystemDialog>();
                Check(draftDialog != null, "la fenêtre d'un nouveau système s'ouvre");
                if (draftDialog != null)
                {
                    Check(!draftDialog.SegmentedForProbe && draftDialog.WordForProbe == "Âge" && draftDialog.YearPatternForProbe == "{a}" && draftDialog.DatePatternForProbe == "{j}/{m}/{année}",
                        "un système neuf : pas de découpage, année « {a} », date « {j}/{m}/{année} » (" + draftDialog.YearPatternForProbe + ", " + draftDialog.DatePatternForProbe + ")");
                    Check(!draftDialog.FoundationNoticeForProbe, "…un système neuf ne porte rien : pas de bandeau « fondation »");
                    Check(!draftDialog.SegmentYearZeroEnabledForProbe, "…sans découpage, la case « an 0 de chaque segment » est grisée");
                    Check(draftDialog.NoticeShownForProbe && draftDialog.MonthDaysForProbe == "31,28,31,30,31,30,31,31,30,31,30,31" && draftDialog.LeapCountForProbe == 1 && draftDialog.DaysForProbe.StartsWith("lundi|mardi|") && draftDialog.DayRowsForProbe == 7,
                        "…prérempli des données de notre monde, et le bandeau vert le dit : nos douze mois, notre bissextile, nos sept jours (15/11) (" + draftDialog.MonthDaysForProbe + ")");
                    Check(draftDialog.ExampleForProbe.Contains("880") && !draftDialog.ExampleForProbe.Contains("A1") && draftDialog.DateExampleForProbe == "→ 12/3/880" && !draftDialog.ProblemShownForProbe,
                        "…l'exemple se lit sans erreur (" + draftDialog.ExampleForProbe + " ; " + draftDialog.DateExampleForProbe + ")");
                    Shot(draftDialog, "frises-20-nouveau-systeme.png");
                    draftDialog.SegmentedForProbe = true;
                    await Settle();
                    Check(draftDialog.YearPatternForProbe == "A{s}.{a}" && draftDialog.ExampleForProbe.Contains("A1.1000 puis A2.1") && draftDialog.SegmentYearZeroEnabledForProbe && !draftDialog.ProblemShownForProbe,
                        "…découpage coché : la notation passe à A{s}.{a}, A1.1000 puis A2.1 (" + draftDialog.YearPatternForProbe + " — " + draftDialog.ExampleForProbe + ")");
                    draftDialog.SetSegmentYearZeroForProbe(true);
                    await Settle();
                    Check(draftDialog.ExampleForProbe.Contains("A1.1000 puis A2.0") && draftDialog.DateExampleForProbe == "→ 12/3/A2.879", "…an 0 par segment : A1.1000 puis A2.0 (" + draftDialog.ExampleForProbe + " ; " + draftDialog.DateExampleForProbe + ")");
                    draftDialog.TryForProbe("3/2/A1.5");
                    await Settle();
                    Check(draftDialog.TryEchoForProbe.Contains("3/2/A1.5"), "…une date jour/mois/année se relit (" + draftDialog.TryEchoForProbe + ")");
                    Shot(draftDialog, "frises-21-nouveau-systeme-ages.png");
                    draftDialog.SegmentedForProbe = false;
                    await Settle();
                    Check(draftDialog.YearPatternForProbe == "{a}", "…découpage décoché : la notation revient à {a}");
                    draftDialog.CancelForProbe();
                }
                Check(await draftTask == null && project.TimeSystems.Count == 2, "annulé : le projet garde ses deux systèmes");

                // — Lot 2 : changer la durée d'une ère. Les briques gardent leur date ; celles qui n'en ont plus attendent.
                var longer = view.System.Clone();
                longer.Segments[0].Length = 7500;
                shell.HistoryForProbe.Run(new Marabook.History.TimeSystemEditAction(project, TimeSystemChange.Build(project, view.System, longer), false));
                await Settle();
                var book = timeline.Timeline.Events.Find(delegate(TimelineEvent e) { return e.Title == "Le livre des marées"; });
                Check(ReferenceEquals(view.System, longer) && view.System.Format(book.Start) == "E2.905" && book.Start.Year == 8404 && view.PendingCountForProbe == 0,
                    "l'ère 1 portée à 7 500 ans : « Le livre des marées » reste en E2.905 et suit sur l'axe (année " + book.Start.Year + ")");
                Check(view.PlacedCountForProbe == 15, "…toutes les briques sont replacées, naissances comprises (" + view.PlacedCountForProbe + ")");
                Shot(view, "frises-15-ere-de-7500-ans.png");
                shell.HistoryForProbe.Undo();
                await Settle();
                Check(view.System.Segments[0].Length == 800 && view.PendingCountForProbe == 0, "Ctrl+Z rend l'ère de 800 ans");
                var shorter = view.System.Clone();
                shorter.Segments[1].Length = 1000;
                shell.HistoryForProbe.Run(new Marabook.History.TimeSystemEditAction(project, TimeSystemChange.Build(project, view.System, shorter), false));
                await Settle();
                Check(view.PendingCountForProbe == 1 && view.InspectorHasTagForProbe("timeline-problems") && view.InspectorHasTagForProbe("timeline-pending") && view.InspectorHasTagForProbe("timeline-problem"),
                    "l'ère 2 raccourcie : « La Grande Tempête » attend dans « Problèmes › Événements en attente » du rail (" + view.PendingCountForProbe + ")");
                Check(view.PlacedCountForProbe == 13, "…elle a quitté l'axe, et la naissance devenue illisible aussi (" + view.PlacedCountForProbe + ")");
                Shot(view.Inspector, "frises-16-rail-problemes.png");
                var waiting = timeline.Timeline.Events.Find(delegate(TimelineEvent e) { return e.IsPending; });
                var pendingTask = TimelineEventDialog.Ask(shell, project, view.System, timeline.Timeline, waiting.Clone(), false);
                await Settle();
                var pendingDialog = OpenWindow<TimelineEventDialog>();
                Check(pendingDialog != null && pendingDialog.GetVisualDescendants().OfType<Border>().Any(delegate(Border b) { return Equals(b.Tag, "event-pending-notice"); }),
                    "rouvrir une brique en attente : la fenêtre dit ce qui ne se lit plus et redemande une date");
                if (pendingDialog != null)
                {
                    Shot(pendingDialog, "frises-17-evenement-en-attente.png");
                    pendingDialog.FillForProbe("La Grande Tempête", "E2.988", "E2.1000");
                    pendingDialog.AcceptForProbe();
                }
                var redated = await pendingTask;
                Check(redated != null && !redated.Deleted && !redated.Event.IsPending && view.System.Format(redated.Event.Start) == "E2.988", "une nouvelle date la sort de l'attente");
                shell.HistoryForProbe.Undo();
                await Settle();
                Check(view.PendingCountForProbe == 0 && view.PlacedCountForProbe == 15 && !view.InspectorHasTagForProbe("timeline-problems"), "Ctrl+Z : plus rien en attente, la section Problèmes disparaît");

                // — Le lien de date (Ctrl+!) dans une fiche : la notation sélectionnée est lue d'office.
                var sheet = FirstTitled(project, "Keira");
                if (sheet != null)
                {
                    shell.Binder.SelectItem(sheet.Id);
                    await Settle();
                    var sheetView = shell.Sheet;
                    // Jouée seule, la fiche s'ouvre sur son onglet Général : le Texte libre n'est pas à l'écran
                    // et ne prend pas le clavier. La cible ouvre l'onglet elle-même (lot S, 30/12).
                    sheetView.ShowTextTabPublic();
                    await Settle();
                    var box = sheetView.BodyBox;
                    var kept = box.Text;
                    box.Text = "Le livre des marées date de E2.905, dit-on.";
                    box.Focus();
                    Ui.Select(box, 28, 6); // « E2.905 »
                    shell.InsertTimeLinkPublic();
                    await Settle();
                    var linkDialog = OpenWindow<TimeLinkDialog>();
                    Check(linkDialog != null, "fiche : Ctrl+! ouvre la fenêtre du lien de date");
                    if (linkDialog != null)
                    {
                        Check(linkDialog.DateForProbe == "E2.905" && linkDialog.DateReadForProbe && linkDialog.TimelineIndexForProbe == 0,
                            "…la notation sélectionnée y est déjà, lue, sur sa frise (« " + linkDialog.DateForProbe + " »)");
                        Shot(linkDialog, "frises-7-lien-de-date.png");
                        linkDialog.AcceptForProbe();
                        await Settle();
                        await Settle();
                    }
                    Check(box.Text == "Le livre des marées date de [[date:Chronique du Littoral@E2.905|E2.905]], dit-on.", "…et le lien remplace la sélection (« " + box.Text + " »)");
                    await Settle();
                    Check(shell.LinksPanelTextsForProbe().Any(delegate(string s) { return s.Contains("E2.905") && s.Contains("Chronique du Littoral"); }), "le panneau Liens du rail dit la date et sa frise");
                    // Suivre le lien : la frise s'ouvre.
                    shell.FollowLinkForProbe("date:Chronique du Littoral@E2.905");
                    await Settle();
                    await Settle();
                    Check(view.IsVisible && view.ShowsItem(timeline), "cliquer un lien de date ouvre sa frise");
                    Shot(view, "frises-8-lien-suivi.png");
                    shell.Binder.SelectItem(sheet.Id);
                    await Settle();
                    box.Text = kept;
                    await Settle();
                }

                // — L'Époque de la bibliothèque des fiches.
                var sheetsRoot = project.Category(Project.KeySheets);
                shell.Binder.SelectItem(sheetsRoot.Id);
                await Settle();
                var library = shell.SheetLibraryForProbe;
                Check(library.IsVisible && !library.EpochOnForProbe, "la bibliothèque a son bouton « Époque », éteint");
                shell.ToggleEpochForProbe(false);
                await Settle();
                Check(library.EpochOnForProbe && (library.EpochChipForProbe ?? "").StartsWith("E3.30"), "allumée : la puce dit la date et la frise (" + library.EpochChipForProbe + ")");
                var keiraSheet = FirstTitled(project, "Keira");
                var maraboutSheet = project.AllItems().FirstOrDefault(delegate(BinderItem i) { return i.Kind == ItemKind.Sheet && i.Title == "Le marabout"; });
                Func<BinderItem, List<string>> cardTexts = delegate(BinderItem item)
                {
                    var card = item == null ? null : library.CardForProbe(item.Id);
                    return card == null ? new List<string>() : card.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock b) { return b.Text ?? ""; }).ToList();
                };
                Func<BinderItem, string, bool> tagged = delegate(BinderItem item, string tag)
                {
                    var card = item == null ? null : library.CardForProbe(item.Id);
                    return card != null && card.GetVisualDescendants().OfType<Control>().Any(delegate(Control c) { return Equals(c.Tag, tag); });
                };
                Check(cardTexts(keiraSheet).Contains("22 ans") && !tagged(keiraSheet, "epoch-dimmed"), "en E3.30, la tuile de Keira dit « 22 ans »");
                Check(cardTexts(maraboutSheet).Contains("89 ans") && !tagged(maraboutSheet, "epoch-skull"), "…celle du marabout « 89 ans », sans crâne");
                Shot(library, "frises-9-epoque-E3-30.png");
                project.Epoch.Notation = "E3.40";
                library.RefreshEpoch();
                await Settle();
                Check(tagged(maraboutSheet, "epoch-dimmed") && tagged(maraboutSheet, "epoch-skull") && cardTexts(maraboutSheet).Any(delegate(string s) { return s.StartsWith("Décédé·e à 93 ans"); }),
                    "en E3.40, la tuile du marabout est grisée, porte le crâne et dit son âge de mort");
                Check(cardTexts(keiraSheet).Contains("32 ans"), "…Keira a 32 ans");
                Check(Epochs.AgeNote(project, keiraSheet) == "(32 ans en E3.40)", "vue wiki : à côté de l'âge, « (32 ans en E3.40) » (" + Epochs.AgeNote(project, keiraSheet) + ")");
                Shot(library, "frises-10-epoque-E3-40.png");
                project.Epoch.Notation = "E3.2";
                library.RefreshEpoch();
                await Settle();
                Check(tagged(keiraSheet, "epoch-dimmed") && !tagged(keiraSheet, "epoch-skull") && cardTexts(keiraSheet).Contains("Naît dans 6 ans"), "en E3.2, Keira n'est pas née : grisée, sans crâne");
                project.Epoch.Notation = "E3.40";
                if (maraboutSheet != null)
                {
                    shell.Binder.SelectItem(maraboutSheet.Id);
                    await Settle();
                    Check(shell.Sheet.EpochSkullShownForProbe && (shell.Sheet.EpochNoteForProbe ?? "").Contains("Décédé·e à 93 ans"), "la fiche d'un mort porte le crâne dans son titre (" + shell.Sheet.EpochNoteForProbe + ")");
                    Shot(shell.Sheet, "frises-11-fiche-mort.png");
                }
                if (keiraSheet != null)
                {
                    shell.Binder.SelectItem(keiraSheet.Id);
                    await Settle();
                    Check(!shell.Sheet.EpochSkullShownForProbe && (shell.Sheet.EpochNoteForProbe ?? "").Contains("32 ans"), "…celle d'une vivante, son âge, sans crâne (" + shell.Sheet.EpochNoteForProbe + ")");
                }
                // — Les dissonances (12/11) : le bouton à droite du champ « Âge », sa fenêtre, l'âge qui saute.
                if (keiraSheet != null)
                {
                    shell.Sheet.ShowGeneralTabForProbe();
                    await Settle();
                    Check(shell.Sheet.GetVisualDescendants().OfType<Button>().Any(delegate(Button b) { return Equals(b.Tag, "sheet-dissonances") && b.IsEffectivelyVisible; }),
                        "la fiche d'un personnage a le bouton « Dissonances » à droite de son âge");
                    var bare = Project.CreateNew();
                    Check(!DissonanceDialog.ForProbe(bare, keiraSheet).CanAddForProbe, "sans système temporel, rien ne s'ajoute dans la fenêtre Dissonances");
                    var dissonances = DissonanceDialog.ForProbe(project, keiraSheet);
                    Check(dissonances.CanAddForProbe && dissonances.RowsForProbe == 0, "avec un système, les deux ajouts sont offerts");
                    dissonances.AddForProbe(Dissonance.Reference, "n'importe quand", null, "19");
                    Check(!dissonances.AcceptForProbe() && dissonances.ErrorForProbe != null, "une date illisible est refusée (" + dissonances.ErrorForProbe + ")");
                    dissonances = DissonanceDialog.ForProbe(project, keiraSheet);
                    dissonances.AddForProbe(Dissonance.Exclusion, "E3.20", "E3.30", null);
                    dissonances.AddForProbe(Dissonance.Reference, "E3.60", null, "19");
                    dissonances.Show();
                    await Settle();
                    Shot((Control)dissonances.Content, "frises-13-dissonances.png");
                    {
                        // Lot 3 (14/11) : en sombre avec « papier blanc », les cartes restaient blanches sous une encre claire.
                        var cards = ((Control)dissonances.Content).GetVisualDescendants().OfType<Border>().Where(delegate(Border b) { return Equals(b.Tag, "dissonance-row"); }).ToList();
                        var darkBefore = Chrome.Dark;
                        var whiteBefore = AppSettings.WhitePaperInDark;
                        AppSettings.WhitePaperInDark = true;
                        Chrome.Toggle(true);
                        App.ApplyTheme(true);
                        await Settle();
                        Func<Avalonia.Media.IBrush, double> light = delegate(Avalonia.Media.IBrush brush)
                        {
                            var solid = brush as Avalonia.Media.ISolidColorBrush;
                            return solid == null ? -1 : (0.299 * solid.Color.R + 0.587 * solid.Color.G + 0.114 * solid.Color.B) / 255.0;
                        };
                        Check(cards.Count == 2 && cards.All(delegate(Border b) { return light(b.Background) >= 0 && light(b.Background) < 0.35; }) && light(Chrome.Ink) > 0.7,
                            "mode sombre (papier blanc compris) : les cartes des dissonances sont sombres sous leur encre claire");
                        Shot((Control)dissonances.Content, "frises-13-dissonances-sombre.png");
                        AppSettings.WhitePaperInDark = whiteBefore;
                        Chrome.Toggle(darkBefore);
                        App.ApplyTheme(darkBefore);
                        await Settle();
                    }
                    Check(dissonances.AcceptForProbe() && keiraSheet.Dissonances.Count == 2, "une période d'exclusion et un point de référence validés");
                    await Settle();
                    shell.Sheet.RefreshEpoch();
                    Check((shell.Sheet.EpochNoteForProbe ?? "").Contains("22 ans (excl.) en E3.40"), "E3.40, après un saut de dix ans : « 22 ans (excl.) » (" + shell.Sheet.EpochNoteForProbe + ")");
                    project.Epoch.Notation = "E3.25";
                    shell.Sheet.RefreshEpoch();
                    Check((shell.Sheet.EpochNoteForProbe ?? "").Contains("Hors-temps en E3.25 · 12 ans en E3.20"), "E3.25, pendant le saut : hors-temps (" + shell.Sheet.EpochNoteForProbe + ")");
                    await Settle();
                    Shot(shell.Sheet, "frises-14-fiche-hors-temps.png");
                    shell.Binder.SelectItem(sheetsRoot.Id);
                    await Settle();
                    library.RefreshEpoch();
                    await Settle();
                    Check(cardTexts(keiraSheet).Contains("Hors-temps") && tagged(keiraSheet, "epoch-dimmed"), "…et sa tuile est en retrait, « Hors-temps »");
                    Shot(library, "frises-15-epoque-hors-temps.png");
                    keiraSheet.Dissonances.Clear();
                    project.Epoch.Notation = "E3.40";
                    library.RefreshEpoch();
                    await Settle();
                }
                // L'époque s'éteint, tout revient.
                shell.Binder.SelectItem(sheetsRoot.Id);
                await Settle();
                shell.ToggleEpochForProbe(false);
                await Settle();
                Check(!library.EpochOnForProbe && !tagged(maraboutSheet, "epoch-dimmed") && !cardTexts(keiraSheet).Contains("32 ans"), "éteinte : plus d'âge ni de tuile grisée");
                project.Epoch.Notation = "E3.30";

                // — Lot 3 (14/11) : le Carnet, toujours au rail, sous le Lexique.
                {
                    var panelBefore = AppSettings.RightPanel;
                    var notebook = shell.NotebookPanelForProbe;
                    Check(Icons.Has("notebook") && shell.RailHasTabForProbe(RightPanel.Notebook), "le rail a l'onglet du Carnet (icône « notebook »)");
                    Check(!shell.RailHasTabForProbe(RightPanel.Lexicon) || shell.RailTabRankForProbe(RightPanel.Notebook) == shell.RailTabRankForProbe(RightPanel.Lexicon) + 1, "…juste sous le Lexique");
                    shell.SetRightPanelForProbe(RightPanel.Notebook);
                    await Settle();
                    Check(AppSettings.RightPanel == RightPanel.Notebook && notebook.IsEffectivelyVisible, "un clic : le Carnet occupe la colonne de droite");
                    Check(notebook.WritingForProbe && notebook.NoteCountForProbe == 1 && notebook.TitleForProbe == Notebook.Untitled, "un carnet neuf : une page vide, la plume prête");
                    notebook.TypeForProbe("# Courses du marabout\n\nNe pas oublier :\n\n- [ ] du **sel**\n- [x] des *plumes*\n\n> Voir [[Keira]].");
                    await Settle();
                    notebook.ReadForProbe();
                    await Settle();
                    var rendered = notebook.RenderedForProbe;
                    var renderedTexts = rendered == null ? new List<TextBlock>() : rendered.GetVisualDescendants().OfType<TextBlock>().ToList();
                    Check(notebook.ReadingForProbe && !notebook.WritingForProbe && notebook.TitleForProbe == "Courses du marabout", "la plume posée, la note se montre mise en forme ; son titre est sa première ligne (" + notebook.TitleForProbe + ")");
                    Check(renderedTexts.Any(delegate(TextBlock b) { return b.FontSize >= 20; }) && !renderedTexts.Any(delegate(TextBlock b) { return (b.Text ?? "").Contains("**") || (b.Text ?? "").StartsWith("#"); }),
                        "…le titre est un vrai titre, plus de marques Markdown à l'écran");
                    notebook.ToggleTaskForProbe(0);
                    await Settle();
                    Check(Notebook.Current.Text.Contains("- [x] du **sel**"), "une case cochée dans la note mise en forme s'écrit dans la note");
                    Shot(notebook, "carnet-1-lecture.png");
                    notebook.Flush();
                    Check(System.IO.File.Exists(Notebook.FilePath()) && !notebook.SaveProblemForProbe, "le carnet s'enregistre à côté des réglages (carnet.json)");
                    notebook.WriteForProbe();
                    await Settle();
                    Check(notebook.WritingForProbe, "un clic dans la note rend la plume");
                    Shot(notebook, "carnet-2-ecriture.png");
                    notebook.AddForProbe();
                    await Settle();
                    Check(notebook.NoteCountForProbe == 2 && notebook.WritingForProbe && notebook.TitleForProbe == Notebook.Untitled, "une nouvelle note : deux pages, la neuve sous les yeux");
                    notebook.SelectForProbe(0);
                    await Settle();
                    Check(notebook.ReadingForProbe && notebook.TitleForProbe == "Courses du marabout", "le sélecteur ramène la première note");
                    shell.Binder.SelectItem(sheetsRoot.Id);
                    await Settle();
                    Check(AppSettings.RightPanel == RightPanel.Notebook && notebook.IsEffectivelyVisible && notebook.TitleForProbe == "Courses du marabout", "le Carnet reste sous les yeux quand on change d'élément");
                    notebook.SelectForProbe(1);
                    notebook.RemoveForProbe();
                    notebook.RemoveForProbe();
                    await Settle();
                    notebook.Flush();
                    Check(notebook.NoteCountForProbe == 1 && Notebook.Current.Text == "", "les notes retirées, le carnet garde une page vide");
                    shell.SetRightPanelForProbe(panelBefore);
                    await Settle();
                }

                // — Le thème sombre.
                shell.Binder.SelectItem(timeline.Id);
                await Settle();
                var wasDark = Chrome.Dark;
                Chrome.Toggle(true);
                App.ApplyTheme(true);
                view.OnThemeChanged();
                await Settle();
                Shot(view, "frises-12-sombre.png");
                Chrome.Toggle(wasDark);
                App.ApplyTheme(wasDark);
                view.OnThemeChanged();
                await Settle();
            }
            catch (Exception error)
            {
                Check(false, "la sonde des frises va au bout (" + error.GetType().Name + " : " + error.Message + ")");
                Console.Error.WriteLine(error);
            }
        }
    }
}
