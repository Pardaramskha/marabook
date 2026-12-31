using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Settings;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>La sonde de l'application (P1, « --probe ») : de vraies
    /// fenêtres, comme les sondes WPF — la coquille sur le projet d'exemple,
    /// la Pile, l'inspecteur, les Préférences, la boîte de message, le thème.
    /// Chaque vérification écrit OK ou ÉCHEC ; le code de retour du processus
    /// est le nombre d'échecs. Tourne sur Windows et sous WSLg.</summary>
    public static partial class Probes
    {
        public static int Failures;
        private static int _checks;

        private static void Check(bool condition, string label)
        {
            _checks++;
            if (!condition) Failures++;
            Console.WriteLine((condition ? "  OK     " : "  ÉCHEC  ") + label);
        }

        /// <summary>La fenêtre ouverte de ce type, ou null (dialogues modaux de la sonde).</summary>
        internal static T OpenWindow<T>() where T : Window
        {
            var lifetime = Avalonia.Application.Current.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
            if (lifetime == null) return null;
            foreach (var window in lifetime.Windows)
                if (window is T && window.IsVisible) return (T)window;
            return null;
        }

        /// <summary>Le premier bouton visible dont le texte contient ce libellé.</summary>
        private static Button FindButton(Visual root, string label)
        {
            foreach (var button in root.GetVisualDescendants().OfType<Button>())
            {
                var text = button.Content as string;
                if (text == null)
                    foreach (var block in button.GetVisualDescendants().OfType<TextBlock>())
                        if (block.Text != null && block.Text.Contains(label)) return button;
                if (text != null && text.Contains(label)) return button;
            }
            return null;
        }

        /// <summary>Une petite image PNG valide (12 × 8, rouge) pour les sondes
        /// d'images (1.0.5-b).</summary>
        private static byte[] ProbePng()
        {
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(12, 8)))
            {
                using (var context = bitmap.CreateDrawingContext())
                    context.FillRectangle(Avalonia.Media.Brushes.Red, new Rect(0, 0, 12, 8));
                using (var stream = new System.IO.MemoryStream())
                {
                    bitmap.Save(stream);
                    return stream.ToArray();
                }
            }
        }

        /// <summary>MARABOOK_PROBE_SHOTS=<dossier> : la photo d'un visuel (fenêtre, vue).</summary>
        private static void Shot(Control visual, string name)
        {
            var shots = Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS");
            if (string.IsNullOrEmpty(shots) || visual == null || visual.Bounds.Width < 1 || visual.Bounds.Height < 1) return;
            try
            {
                var size = new PixelSize((int)Math.Ceiling(visual.Bounds.Width), (int)Math.Ceiling(visual.Bounds.Height));
                using (var shot = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96, 96)))
                {
                    shot.Render(visual);
                    // 22/12 : un nom donné sans extension (les images de l'aide) sortait sans « .png ».
                    shot.Save(System.IO.Path.Combine(shots, System.IO.Path.HasExtension(name) ? name : name + ".png"));
                }
            }
            catch (Exception error) { Console.Error.WriteLine("[sonde] image " + name + " : " + error.Message); }
        }

        /// <summary>MARABOOK_PROBE_SHOTS : des arbres d'exemple (1.1.1) dans une
        /// fenêtre à part — une famille élargie aux lignées colorées, les cases
        /// « ??? », le tracé progressif figé à trois instants.</summary>
        private static async Task GenealogyShots()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS"))) return;
            var saved = RelationKinds.Active;
            RelationKinds.Active = null;
            try
            {
                var project = Project.CreateNew();
                var template = project.CharacterTemplate();
                var sheets = project.Category(Project.KeySheets);
                Func<string, string, BinderItem> make = delegate(string title, string gender)
                {
                    var item = new BinderItem { Kind = ItemKind.Sheet, Title = title, TemplateId = template.Id };
                    foreach (var field in template.Fields)
                        if (field.Name == SheetDefaults.FieldGender) item.FieldValues[field.Id] = gender;
                    sheets.Children.Add(item);
                    return item;
                };
                Action<BinderItem, string, BinderItem> link = delegate(BinderItem from, string kind, BinderItem to)
                {
                    var relation = new SheetRelation { Kind = kind, TargetId = to.Id };
                    from.Relations.Add(relation);
                    RelationSync.Mirror(project, from, relation, null);
                };
                var raeza = make("Raeza", "Femme"); var zenxix = make("Zenxix", "Homme"); var mirel = make("Mirel", "Femme");
                var kael = make("Kael", "Homme"); var ilya = make("Ilya", "Femme"); var toren = make("Toren", "Homme");
                var sorha = make("Sorha", "Femme"); var davn = make("Davn", "Homme"); var lyss = make("Lyss", "Femme");
                var orin = make("Orin", "Homme"); var nima = make("Nima", "Femme"); var vexa = make("Vexa", "Femme");
                var halden = make("Halden", "Homme"); var yselle = make("Yselle", "Femme"); var brann = make("Brann", "Homme");
                project.RelinkParents();
                // Raeza : son grand-père Zenxix et sa grand-mère Mirel, sans parents connus (« ??? ») ;
                // son mari Kael, leurs enfants Ilya et Toren ; sa sœur Sorha ; sa tante Vexa.
                link(raeza, "Grand-père", zenxix); link(raeza, "Grand-mère", mirel); link(zenxix, "Femme", mirel);
                link(raeza, "Mari", kael); link(raeza, "Fille", ilya); link(raeza, "Fils", toren);
                link(kael, "Fille", ilya); link(kael, "Fils", toren);
                link(raeza, "Sœur", sorha); link(raeza, "Tante", vexa);
                raeza.Relations.Add(new SheetRelation { Kind = "Mentor", Name = "Maître Ouro" });
                // Kael : ses parents Halden et Yselle, son frère Brann.
                link(kael, "Père", halden); link(kael, "Mère", yselle); link(halden, "Femme", yselle); link(kael, "Frère", brann);
                link(brann, "Père", halden); link(brann, "Mère", yselle);
                // Sorha : son mari Davn, leur fille Lyss.
                link(sorha, "Mari", davn); link(sorha, "Fille", lyss); link(davn, "Fille", lyss);
                link(kael, "Tante", nima); // sans grands-parents de ce côté : un lien en tirets

                var view = new GenealogyView();
                var window = new Window { Width = 1500, Height = 900, Content = view, Title = "Généalogie (sonde)", ShowInTaskbar = false };
                window.Show();
                await Settle();
                view.Load(project, raeza, true);
                await Settle();
                view.SetProgressForProbe(1);
                await Settle();
                Shot(view, "genealogie-raeza-couleurs-et-etapes-manquantes.png");
                view.SetProgressForProbe(0.25); await Settle(); Shot(view, "genealogie-raeza-trace-1.png");
                view.SetProgressForProbe(0.55); await Settle(); Shot(view, "genealogie-raeza-trace-2.png");
                view.SetProgressForProbe(0.85); await Settle(); Shot(view, "genealogie-raeza-trace-3.png");
                view.Load(project, kael);
                await Settle();
                Shot(view, "genealogie-kael-lignees.png");
                view.Load(project, zenxix);
                await Settle();
                Shot(view, "genealogie-zenxix-descendance.png");
                window.Close();
                await Settle();
            }
            catch (Exception error) { Console.Error.WriteLine("[sonde] arbres d'exemple : " + error); }
            finally { RelationKinds.Active = saved; }
        }

        /// <summary>2.0.0 (21/12, Rémi) — sonde ciblée MARABOOK_PROBE_ONLY=genealogie :
        /// pas de filiation d'office (le grand-père maternel), les relations
        /// étendues et leur pastille, le code couleur des liens du même niveau.</summary>
        private static async Task ProbeGenealogyBonds()
        {
            var saved = RelationKinds.Active;
            RelationKinds.Active = null;
            Window window = null;
            try
            {
                var project = Project.CreateNew();
                var template = project.CharacterTemplate();
                var sheets = project.Category(Project.KeySheets);
                Func<string, string, BinderItem> make = delegate(string title, string gender)
                {
                    var item = new BinderItem { Kind = ItemKind.Sheet, Title = title, TemplateId = template.Id };
                    foreach (var field in template.Fields)
                        if (field.Name == SheetDefaults.FieldGender) item.FieldValues[field.Id] = gender;
                    sheets.Children.Add(item);
                    project.RelinkParents();
                    return item;
                };
                Action<BinderItem, string, BinderItem> link = delegate(BinderItem from, string kind, BinderItem to)
                {
                    var relation = new SheetRelation { Kind = kind, TargetId = to.Id };
                    from.Relations.Add(relation);
                    RelationSync.Mirror(project, from, relation, null);
                };
                var view = new GenealogyView();
                window = new Window { Width = 1500, Height = 900, Content = view, Title = "Généalogie (sonde)", ShowInTaskbar = false };
                window.Show();
                await Settle();
                Func<string, int> tagged = delegate(string tag) { return view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Line>().Count(l => Equals(l.Tag, tag)); };
                Func<string, int> badges = delegate(string tag) { return view.GetVisualDescendants().OfType<Border>().Count(b => Equals(b.Tag, tag)); };

                // — Le grand-père côté mère ; un autre grand-père dont on ne sait pas le côté.
                var lina = make("Lina", "Femme"); var paul = make("Paul", "Homme"); var marie = make("Marie", "Femme");
                var georges = make("Georges", "Homme"); var odette = make("Odette", "Femme");
                link(lina, "Père", paul); link(lina, "Mère", marie); link(paul, "Femme", marie);
                link(marie, "Père", georges); link(georges, "Femme", odette);
                view.Load(project, lina);
                await Settle();
                Check(tagged("genealogy-dashed") == 0 && tagged("genealogy-bond:spouse") >= 2, "grand-père maternel seul : tout se rattache, deux couples d'époux, aucun tiret (" + tagged("genealogy-dashed") + " tirets)");
                Check(badges("genealogy-extended") == 2, "…Georges et Odette, que la fiche de Lina ne nomme pas, portent la pastille « relation étendue » (" + badges("genealogy-extended") + ")");
                Shot(view, "genealogie-2-grand-pere-maternel.png");
                lina.Relations.Add(new SheetRelation { Kind = "Grand-père", Name = "Léon" });
                view.Refresh();
                await Settle();
                Check(tagged("genealogy-dashed") >= 3, "un grand-père sans côté connu, deux parents : il pend en tirets du personnage, sans filiation d'office (" + tagged("genealogy-dashed") + " traits)");
                Shot(view, "genealogie-2-grand-pere-sans-cote.png");

                // — Les relations étendues : l'ex de la mère, et le fils de l'ex.
                var keira = make("Keira", "Femme"); var zoe = make("Zoé", "Femme"); var judith = make("Judith", "Femme"); var ugo = make("Ugo", "Homme");
                link(keira, "Mère", zoe); link(zoe, "Ex", judith); link(judith, "Fils", ugo);
                view.Load(project, keira);
                await Settle();
                var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Check(texts.Contains("Judith") && texts.Contains("Ex de Zoé") && texts.Contains("Ugo"), "Keira, fille de Zoé ; Zoé, ex de Judith : Judith (« Ex de Zoé ») et son fils sont dans l'arbre de Keira");
                Check(badges("genealogy-extended") == 2, "…tous deux marqués d'une pastille (" + badges("genealogy-extended") + ")");
                var exLines = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Line>().Where(l => Equals(l.Tag, "genealogy-bond:ex")).ToList();
                Check(exLines.Count >= 1 && exLines.All(l => l.StrokeDashArray != null && l.StrokeDashArray.Count == 2), "…le lien Zoé–Judith est celui des ex : gris, en pointillé (" + exLines.Count + ")");
                Check(texts.Any(t => t != null && t.StartsWith("Relation étendue")) && view.GetVisualDescendants().OfType<StackPanel>().Any(p => Equals(p.Tag, "genealogy-legend-bonds")), "…la légende explique la pastille et la couleur des liens");
                Shot(view, "genealogie-2-relations-etendues.png");

                // — Le code couleur des liens du même niveau.
                var ada = make("Ada", "Femme"); var bo = make("Bo", "Homme"); var cy = make("Cy", "Homme"); var dee = make("Dee", "Femme");
                var eve = make("Eve", "Femme"); var gus = make("Gus", "Homme"); var hal = make("Hal", "Homme"); var ivy = make("Ivy", "Femme");
                link(ada, "Mari", bo); link(ada, "Ex", cy); link(ada, "Sœur", dee); link(ada, "Cousine", eve);
                link(ada, "Amoureux", gus); link(ada, "Amant", hal); link(ada, "Sœur", ivy); link(dee, "Sœur", ivy);
                view.Load(project, ada);
                await Settle();
                var missingTags = new List<string>();
                foreach (var family in new[] { "spouse", "ex", "sibling", "cousin", "lover", "amant" })
                    if (tagged("genealogy-bond:" + family) == 0) missingTags.Add(family);
                Check(missingTags.Count == 0, "mari, ex, sœur, cousine, amoureux, amant : un lien par famille" + (missingTags.Count > 0 ? " (manque : " + string.Join(", ", missingTags.ToArray()) + ")" : ""));
                var colors = new HashSet<Avalonia.Media.Color>();
                foreach (var family in new[] { "spouse", "ex", "sibling", "cousin", "lover", "amant" }) colors.Add(GenealogyView.BondColor(family));
                Check(colors.Count == 6, "…et six teintes distinctes");
                Check(tagged("genealogy-dashed") == 0, "…la sœur et la cousine sans parents connus ne pendent plus en tirets : leur lien est tracé (" + tagged("genealogy-dashed") + ")");
                var legend = view.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(p => Equals(p.Tag, "genealogy-legend-bonds"));
                Check(legend != null && legend.Children.Count == 6, "…la légende nomme les six familles de liens (" + (legend == null ? 0 : legend.Children.Count) + ")");
                Shot(view, "genealogie-2-code-couleur-des-liens.png");
            }
            catch (Exception error) { Failures++; Console.WriteLine("  ÉCHEC  sonde de la généalogie 2.0.0 : " + error); }
            finally
            {
                RelationKinds.Active = saved;
                if (window != null) { window.Close(); await Settle(); }
            }
        }

        /// <summary>Attend qu'une condition tienne, au plus ce délai (25/12) : sur une machine lente ou sous un vrai
        /// fenêtrage, un menu, une animation ou une peinture n'arrivent pas toujours dans le tour d'après.</summary>
        private static async Task<bool> ProbeUntil(Func<bool> met, int milliseconds)
        {
            var started = DateTime.UtcNow;
            while (true)
            {
                await Settle();
                if (met()) return true;
                if ((DateTime.UtcNow - started).TotalMilliseconds >= milliseconds) return false;
                await Task.Delay(40);
            }
        }

        // — Les mesures de la sonde (lot S, 30/12/2026) : combien de fois elle attend, et combien de temps.
        private static int _settles;
        private static long _settleTicks;

        /// <summary>La pause de garde de Settle(), en millisecondes (MARABOOK_PROBE_PAUSE, 4 d'office). Ce n'est pas
        /// une attente : le temps qu'un travail de fond tout juste fini reposte sa suite sur l'interface.</summary>
        private static readonly int SettleGuard = ReadSettleGuard();

        private static int ReadSettleGuard()
        {
            int value;
            return int.TryParse(Environment.GetEnvironmentVariable("MARABOOK_PROBE_PAUSE"), out value) && value >= 0 && value <= 2000 ? value : 4;
        }

        /// <summary>Rend la main quand l'interface est au repos (lot S, 30/12/2026). Avant, 120 ms à chaque appel :
        /// 3 263 appels, six minutes et demie d'attente dans la sonde complète. Maintenant : la file du Dispatcher
        /// vidée jusqu'au repos, UNE IMAGE rendue, une courte pause de garde, puis la file vidée encore.
        /// L'image compte : Avalonia fait la mise en page et rend l'arbre visible au toucher (le clic d'une
        /// sonde passe par là) dans sa passe de rendu, au plus soixante fois par seconde — une file vide ne
        /// dit pas que la passe a eu lieu. Ce qui dépend d'une MINUTERIE ou d'une ANIMATION ne s'attend pas
        /// ici : la sonde attend sa condition avec ProbeUntil.</summary>
        /// <summary>LE POSTE PARTAGÉ LENT (31/12/2026) : le Mac Intel de GitHub, qui sert plusieurs travaux à la
        /// fois — la même sonde y mesure 30 ms un jour et 117 le lendemain, sans que le code ait changé. Les
        /// contrôles de DURÉE y prennent de la marge ; partout ailleurs (et chez qui développe) ils restent
        /// stricts. Ce qui se compte (recalculs, passes, lignes) ne prend jamais de marge.</summary>
        internal static bool SharedSlowRunner
        {
            get
            {
                return Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"
                    && System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX)
                    && System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.X64;
            }
        }

        private static async Task Settle()
        {
            if (Restful) await Task.Delay(120);
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            _settles++;
            // La garde ne passe pas par Task.Delay : sous Windows, la minuterie du système arrondit toute
            // attente à 16 ms environ, et la sonde appelle Settle() près de six mille fois. On refait le tour de
            // la file, au repos, jusqu'à la fin de la garde : les minuteries et les suites des travaux de fond
            // y passent comme dans l'application.
            var guard = SettleGuard * System.Diagnostics.Stopwatch.Frequency / 1000;
            await Idle();
            // La Pile se reconstruit 300 ms après une navigation ou un enregistrement : au repos, c'est fait.
            if (_frameSource != null) _frameSource.FlushBinderRebuildForProbe();
            await NextFrame();
            while (true)
            {
                await Idle();
                if (System.Diagnostics.Stopwatch.GetTimestamp() - started >= guard) break;
                System.Threading.Thread.Yield();
            }
            _settleTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }

        /// <summary>Un tour de la file au repos, avec un plafond : sur une machine lente, une minuterie dont le
        /// tour coûte plus que sa période peut tenir le repos à distance indéfiniment (relecture du lot S).</summary>
        private static async Task Idle()
        {
            var turn = Dispatcher.UIThread.InvokeAsync(delegate { }, DispatcherPriority.ContextIdle).GetTask();
            if (turn.IsCompleted) return;
            try { await turn.WaitAsync(TimeSpan.FromMilliseconds(250)); } catch (TimeoutException) { }
        }

        /// <summary>Le repos d'une MESURE de durée : un vrai temps mort, celui de l'ancien Settle(). Entre deux
        /// frappes chronométrées, le travail de fond de la frappe précédente (capture du jour, statistiques,
        /// correction) doit avoir fini — sinon c'est lui qu'on mesure (macOS Intel : 20 ms devenus 72).
        /// Aussi le Settle() des essais de modules, écrits contre ce délai.</summary>
        internal static async Task Rest()
        {
            if (!Restful) await Task.Delay(120);
            await Settle();
        }

        /// <summary>Ce que coûte UN repos sur cette machine, sans rien à faire : la médiane de cinq. Une mesure
        /// de frappe chronomètre « dix frappes et dix repos » puis retranche les repos ; retrancher 120 ms
        /// d'office comptait pour de la frappe ce que l'horloge de la machine ajoute à chaque repos (macOS de
        /// la CI : 100 ms « par touche » panneau fermé, contre 19 sous Windows). Jamais moins de 120 ms : la
        /// mesure n'est jamais plus sévère qu'avant.</summary>
        internal static async Task<double> RestCost()
        {
            var samples = new List<double>();
            for (var i = 0; i < 5; i++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                await Rest();
                samples.Add(watch.Elapsed.TotalMilliseconds);
            }
            samples.Sort();
            return Math.Max(120, samples[2]);
        }

        /// <summary>Les cibles qui mesurent une durée (frappe dans un gros écrit, image du globe animé) : leurs
        /// seuils ont été réglés quand chaque Settle() valait 120 ms de temps mort, et toute leur préparation
        /// (ouverture d'un écrit de 250 pages, pagination, capture du jour) finissait pendant ces temps morts.
        /// Sans eux, on mesure la préparation : macOS Intel passait de 20 à 75 ms par frappe, macOS arm64 de
        /// quelques millisecondes à 180 par image (essais à blanc du 30/12). Elles gardent donc l'ancien repos.
        /// tools/sonde.ps1 les joue seules, pour la même raison.</summary>
        internal static readonly HashSet<string> MeasuringTargets = new HashSet<string> { "dette", "cartes", "panneau", "correction-livre", "carnet" };
        internal static bool Restful;

        private static MainWindow _frameSource;

        /// <summary>La prochaine passe de rendu d'Avalonia, finie : mise en page faite, arbre du toucher à jour.
        /// Le plafond (250 ms) ne sert que si la fenêtre ne rend plus rien — fermée, ou réduite.</summary>
        private static async Task NextFrame()
        {
            var top = _frameSource;
            if (top == null) return;
            // EN FENÊTRE VISIBLE (31/12/2026) : le début d'une image ne suffit pas. Ce qui répond au clic vient
            // de la scène RENDUE ; rendre la main au battement laissait un clic injecté viser la scène d'avant
            // (le nom d'une section de la Pile tout juste reconstruite : le clic tombait sur le fond de la liste).
            // On attend donc que le lot de composition en cours soit rendu — une image, pas davantage.
            if (!ProbeInput.IsHeadless(top))
            {
                try
                {
                    var visual = Avalonia.Rendering.Composition.ElementComposition.GetElementVisual(top);
                    if (visual != null)
                    {
                        var rendered = visual.Compositor.RequestCompositionBatchCommitAsync().Rendered;
                        if (!rendered.IsCompleted)
                            try { await rendered.WaitAsync(TimeSpan.FromMilliseconds(250)); } catch (TimeoutException) { }
                        return;
                    }
                }
                catch (Exception) { } // fenêtre en cours de fermeture : le battement de l'écran fait foi
            }
            var frame = new TaskCompletionSource<bool>();
            try { top.RequestAnimationFrame(delegate { frame.TrySetResult(true); }); }
            catch (Exception) { return; }
            // Sans écran, l'image ne dépend d'aucun écran : on la demande tout de suite au lieu d'attendre le
            // battement à soixante images par seconde (16 ms perdues par appel, près de six mille fois).
            if (_forceFrames)
                try { Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                catch (Exception) { _forceFrames = false; } // fenêtre visible : le battement de l'écran fait foi
            if (frame.Task.IsCompleted) return;
            try { await frame.Task.WaitAsync(TimeSpan.FromMilliseconds(250)); } catch (TimeoutException) { }
        }

        private static bool _forceFrames = Environment.GetEnvironmentVariable("MARABOOK_PROBE_BATTEMENT") != "1";

        private static double SettleSeconds { get { return _settleTicks / (double)System.Diagnostics.Stopwatch.Frequency; } }

        public static async Task Run(MainWindow shell)
        {
            Console.WriteLine("== Sonde Avalonia P1-P2 (" + AppPlatform.OsName + ")");
            ToolsCollapsedAtStart = BinderView.CollapsedSections.Contains("Outils"); // lot 30 : avant tout geste
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _frameSource = shell;
            try
            {
                await Settle();
                // Sonde ciblée (MARABOOK_PROBE_ONLY) ou complète : les mêmes cibles, voir ProbesCibles.cs.
                await RunTargets(shell);
            }
            catch (Exception error)
            {
                Failures++;
                Console.WriteLine("  ÉCHEC  exception : " + error);
            }
            Console.WriteLine("-- durée de la sonde : " + clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s · " + _settles + " appels à Settle() · "
                + SettleSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s d'attente");
            Console.WriteLine(Failures == 0 ? "SONDE OK (" + _checks + " vérifications)" : "*** SONDE : " + Failures + " échec(s) sur " + _checks + " ***");
        }

        /// <summary>Les correctifs de la 1.1.0 (26/10) : la Pile en sections,
        /// les pastilles en icônes, le « + » des catégories, les tags, le
        /// filtre par tag, le dépôt sur une catégorie, la suppression d'une
        /// catégorie avec son modèle, F1/F2 et le bouton Généalogie, l'objectif
        /// et la limite d'un écrit (liseré rouge), le catalogue de polices
        /// (comptes de styles sans plantage, exclues en bas), les filets des
        /// Préférences et les facettes du panneau des styles.</summary>
        private static async Task Probe110(MainWindow shell)
        {
            var project = shell.Project;

            // — La Pile en sections.
            if (BinderView.CollapsedSections.Contains("Outils")) shell.Binder.ToggleSectionForProbe("Outils"); // repliée au lancement (lot 30)
            var rows = shell.Binder.TopRowsForProbe();
            var joined = string.Join(" | ", rows.ToArray());
            Check(rows.IndexOf("Écriture") >= 0 && rows.IndexOf("Encyclopédie") > rows.IndexOf("Écriture")
                && rows.IndexOf("Structure") > rows.IndexOf("Encyclopédie") && rows.IndexOf("Outils") > rows.IndexOf("Structure"),
                "Pile : les sections Écriture, Encyclopédie, Structure, Outils dans l'ordre (" + joined + ")");
            Check(rows.IndexOf("Écrits") == rows.IndexOf("Écriture") + 1 && rows.IndexOf("Recherche") == rows.IndexOf("Écrits") + 1, "…Écrits puis Recherche sous Écriture");
            Check(rows.IndexOf("Fiches") == rows.IndexOf("Encyclopédie") + 1 && rows.IndexOf("Dictionnaire") == rows.IndexOf("Fiches") + 1, "…Fiches puis Dictionnaire sous Encyclopédie");
            Check(rows.IndexOf("Plans") == rows.IndexOf("Structure") + 1 && rows.IndexOf("Atelier") == rows.IndexOf("Outils") + 1 && rows.IndexOf("En construction") < 0, "…Plans sous Structure, l'Atelier sous Outils (plus d'« En construction »)");
            Check(rows.Count >= 2 && rows[rows.Count - 1] == "Corbeille" && rows[rows.Count - 2] == "—", "…la Corbeille en dernier, derrière un simple filet");
            shell.Binder.ToggleSectionForProbe("Encyclopédie");
            await Settle();
            rows = shell.Binder.TopRowsForProbe();
            Check(!rows.Contains("Fiches") && !rows.Contains("Dictionnaire") && rows.Contains("Encyclopédie  (2)"), "section repliée : ses racines disparaissent, son compte s'affiche (" + string.Join(" | ", rows.ToArray()) + ")");
            shell.Binder.SelectItem(project.Category(Project.KeySheets).Id);
            await Settle();
            rows = shell.Binder.TopRowsForProbe();
            Check(rows.Contains("Fiches") && !BinderView.CollapsedSections.Contains("Encyclopédie") && shell.SheetLibraryForProbe.IsVisible, "sélectionner une racine d'une section repliée la déplie et ouvre la vue");

            // — La bibliothèque : pastilles en icônes, « + », icône choisie.
            var library = shell.SheetLibraryForProbe;
            var chips = library.ChipsForProbe();
            Check(chips.Count > 1 && chips[0].StartsWith("chip:Toutes#") && Icons.Has("all"), "bibliothèque : « Toutes » porte l'icône « all » et son compte (" + string.Join(" ", chips.ToArray()) + ")");
            var plainChips = 0;
            foreach (var chip in chips) if (!chip.Contains("#") && !chip.EndsWith("*") || chip.EndsWith("#+")) plainChips++;
            Check(plainChips == chips.Count - 1, "…les autres pastilles sont des icônes seules, sans compte ni nom (« + » sur les vides)");
            var top = project.TopCategories()[0];
            var second = project.TopCategories()[1];
            library.SetCategoryIcon(top, "fiche-objet");
            await Settle();
            chips = shell.SheetLibraryForProbe.ChipsForProbe();
            Check(chips.Contains("chip:" + top.Name + "*") && SheetLibraryView.CategoryIcon(top, project) == "fiche-objet", "une icône choisie marque la pastille d'une astérisque (" + string.Join(" ", chips.ToArray()) + ")");
            Check(shell.UndoPublic() && top.Icon == null, "…annulable");
            await Settle();
            library = shell.SheetLibraryForProbe;
            var plusCount = 0;
            foreach (var button in library.GetVisualDescendants().OfType<Button>())
                if ((button.Tag as string ?? "").StartsWith("plus:")) plusCount++;
            Check(plusCount > 0, "chaque rangée de catégorie et chaque boîte de sous-catégorie ont leur « + » (" + plusCount + ")");
            var created = library.CreateSheetIn(top, "Fiche du plus (sonde)");
            await Settle();
            Check(created.CategoryId == top.Id && created.TemplateId == top.TemplateId && shell.Sheet.HasItem, "le « + » crée la fiche dans la catégorie, sur son modèle de base, et l'ouvre");

            // — Les tags, dans le Général du rail, puis le filtre de la bibliothèque.
            Check(shell.TagsSectionVisibleForProbe, "fiche ouverte : la section Tags du Général est là");
            shell.AddTagForProbe("héros");
            shell.AddTagForProbe("  Héros ");
            shell.AddTagForProbe("mage noir");
            await Settle();
            Check(created.Tags.Count == 2 && created.Tags[0] == "héros" && created.Tags[1] == "mage noir", "les tags s'ajoutent un par un, sans doublon (" + string.Join(", ", created.Tags.ToArray()) + ")");
            Check(shell.TagChipsForProbe().Count == 2 && shell.TagChipsForProbe()[1] == "tag:mage noir", "…en puces dans le Général");
            Check(shell.TagInputForProbe.ItemCount == 2, "la flèche du champ des tags liste les tags du projet (" + shell.TagInputForProbe.ItemCount + ", 31/10)");
            // L'amplitude du suivi (31/10, Rémi : plantage) : choisir une entrée
            // ne vide plus la liste pendant la validation de la sélection.
            {
                var filter = shell.Sheet.PresenceFilterForProbe;
                var choices = filter.ItemCount;
                if (choices > 1)
                {
                    filter.SelectedIndex = 1;
                    await Settle();
                    Check(filter.SelectedIndex == 1 && filter.ItemCount == choices, "changer l'amplitude du suivi d'une fiche ne plante plus et garde ses " + choices + " choix (31/10)");
                    filter.SelectedIndex = 0;
                    await Settle();
                }
                else Check(false, "l'amplitude du suivi offre des écrits à choisir (" + choices + ")");
            }
            // L'Encyclopédie (31/10) : l'export HTML de toutes les fiches de la démo.
            {
                var keep = Environment.GetEnvironmentVariable("MARABOOK_ENCYCLOPEDIA_FOLDER"); // un dossier à garder, pour regarder le résultat
                var folder = string.IsNullOrEmpty(keep) ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-sonde-encyclopedie-" + Guid.NewGuid().ToString("N")) : keep;
                try
                {
                    var files = shell.ExportEncyclopediaForProbe(folder);
                    var index = System.IO.Path.Combine(folder, "index.html");
                    var home = System.IO.File.Exists(index) ? System.IO.File.ReadAllText(index) : "";
                    Check(files >= 4 && home.Contains("<title>Encyclopédie de ") && home.Contains("Keira Varenh") && System.IO.Directory.Exists(System.IO.Path.Combine(folder, "fiches")) && System.IO.File.Exists(System.IO.Path.Combine(folder, "encyclopedie.css")),
                        "l'Encyclopédie HTML de la démo s'écrit : accueil, feuille de styles, pages des fiches (" + files + " fichiers)");
                }
                finally { if (string.IsNullOrEmpty(keep)) { try { System.IO.Directory.Delete(folder, true); } catch (System.IO.IOException) { } } }
            }
            // Le dialogue de l'Encyclopédie (1/11) : ce qui est entré revient (fiches cochées, « ouvrir après »), l'accent est un bouton au nuancier.
            {
                BinderItem keira = null;
                foreach (var item in shell.Project.AllItems()) if (item.Kind == ItemKind.Sheet && item.Title == "Keira Varenh") { keira = item; break; }
                var remembered = new EncyclopediaOptions { Accent = "#C0392B", OpenAfter = false };
                if (keira != null) remembered.SheetIds.Add(keira.Id);
                var snapshot = EncyclopediaExportDialog.SnapshotForProbe(shell, shell.Project, Exchange.EncyclopediaSelection.All(), remembered);
                Check(keira != null && snapshot.StartsWith("1/") && snapshot.Contains("#C0392B") && snapshot.Contains("sans-couverture") && snapshot.EndsWith("n-ouvre-pas"),
                    "le dialogue de l'Encyclopédie reprend la dernière sélection, l'accent et « ouvrir après » (" + snapshot + ")");
                var fromSheet = keira == null ? "" : EncyclopediaExportDialog.SnapshotForProbe(shell, shell.Project, Exchange.EncyclopediaSelection.Sheet(keira.Id), new EncyclopediaOptions());
                Check(fromSheet.StartsWith("1/") && fromSheet.Contains("#5B67D8") && fromSheet.EndsWith("ouvre") && !fromSheet.EndsWith("n-ouvre-pas"), "…depuis une fiche : elle seule, l'accent d'office (" + fromSheet + ")");
                // L'aperçu d'une fiche au survol d'un lien (1/11) : la carte porte le titre, le modèle et le début du Texte libre.
                var card = keira == null ? null : SheetPreview.Card(keira, shell.Project);
                var cardText = card == null ? "" : string.Join(" | ", card.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock b) { return b.Text ?? ""; }).ToArray());
                Check(card != null && cardText.Contains("Keira Varenh") && cardText.Length > "Keira Varenh".Length + 10, "la carte d'aperçu de Keira : titre, modèle, extrait du Texte libre (" + (cardText.Length > 90 ? cardText.Substring(0, 90) + "…" : cardText) + ")");
            }
            // Le succès secret (31/10) : un clic le gagne, un autre le perd.
            {
                var hadCurious = AppSettings.Achievements.ContainsKey(Achievements.Curious);
                shell.ClickSecretAchievementForProbe(Achievements.Curious);
                await Settle();
                var afterFirst = AppSettings.Achievements.ContainsKey(Achievements.Curious);
                shell.ClickSecretAchievementForProbe(Achievements.Curious);
                await Settle();
                var afterSecond = AppSettings.Achievements.ContainsKey(Achievements.Curious);
                Check(afterFirst != hadCurious && afterSecond == hadCurious, "« Il suffit d'être curieux » se gagne puis se perd au clic (" + hadCurious + " → " + afterFirst + " → " + afterSecond + ")");
            }
            // Le champ des tags propose les tags du projet (31/10, Rémi : « ne propose pas les tags déjà présents »).
            var tagBox = shell.TagInputForProbe;
            {
                // Une frappe réelle dans le champ interne, la liste native « ouverte »
                // comme après un clic dans un ComboBox vide (31/10) : le menu paraît quand même.
                var inner = tagBox.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
                if (inner != null)
                {
                    tagBox.IsDropDownOpen = true;
                    inner.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.M, Source = inner });
                    inner.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "ma", Source = inner });
                    await Settle();
                    Check(tagBox.Text == "ma" && Suggestions.IsOpenFor(tagBox) && !tagBox.IsDropDownOpen, "une frappe dans le champ des tags, sans élément natif, propose les tags même si la liste vide s'était « ouverte » au clic (31/10)");
                    inner.Text = "";
                    await Settle();
                }
            }
            Suggestions.AssumeFocusForProbe = true;
            tagBox.Text = "mag";
            await Settle();
            Check(Suggestions.IsOpenFor(tagBox), "taper « mag » dans le champ des tags propose « mage noir » (autocomplète, 31/10)");
            tagBox.Text = "";
            await Settle();
            Suggestions.AssumeFocusForProbe = false;
            Check(shell.UndoPublic() && created.Tags.Count == 1, "…annulable");
            await Settle();
            shell.Binder.SelectItem(project.Category(Project.KeySheets).Id);
            await Settle();
            library = shell.SheetLibraryForProbe;
            Check(library.TagChoicesForProbe == 2, "le filtre par tag propose « Tous les tags » puis « héros » (" + library.TagChoicesForProbe + ")");
            library.FilterByTagForProbe("héros");
            await Settle();
            Check(library.CardsCountForProbe == 1, "filtré par tag : la seule fiche taguée reste (" + library.CardsCountForProbe + ")");
            library.FilterByTagForProbe(null);
            await Settle();
            Check(library.CardsCountForProbe > 1, "sans filtre : toutes reviennent");

            // — Le dépôt d'une tuile sur une catégorie.
            library.DropOnCategoryForProbe(new[] { created.Id }, second.Id);
            await Settle();
            Check(created.CategoryId == second.Id, "une tuile lâchée sur une catégorie en change (" + second.Name + ")");
            Check(shell.UndoPublic() && created.CategoryId == top.Id, "…annulable");
            await Settle();

            // — Supprimer une catégorie avec son modèle, en un cran.
            var probeTemplate = new SheetTemplate { Name = "Modèle sonde" };
            var probeCategory = new SheetCategory { Name = "Catégorie sonde", TemplateId = probeTemplate.Id };
            project.Templates.Add(probeTemplate);
            project.SheetCategories.Add(probeCategory);
            shell.SheetLibraryForProbe.DeleteCategoryNow(probeCategory, probeTemplate);
            await Settle();
            Check(!project.SheetCategories.Contains(probeCategory) && !project.Templates.Contains(probeTemplate), "supprimer la catégorie avec son modèle retire les deux");
            Check(shell.UndoPublic() && project.SheetCategories.Contains(probeCategory) && project.Templates.Contains(probeTemplate), "…et Ctrl+Z rend les deux");
            project.SheetCategories.Remove(probeCategory);
            project.Templates.Remove(probeTemplate);
            created.Parent.Children.Remove(created);
            shell.Binder.Rebuild();
            await Settle();

            // — F1 / F2 et le bouton Généalogie. Le projet d'exemple n'a que
            //   des personnages : un lieu de passage sert de fiche sans relations.
            BinderItem character = null, other = null;
            foreach (var item in project.AllItems())
            {
                if (item.Kind != ItemKind.Sheet || item.RootCategory().CategoryKey == Project.KeyTrash) continue;
                var template = project.TemplateOf(item);
                if (template == null) continue;
                if (template.Relations && character == null) character = item;
                if (!template.Relations && item.Relations.Count == 0 && other == null) other = item;
            }
            BinderItem placeOfPassage = null;
            if (other == null)
            {
                SheetCategory placeCategory = null;
                foreach (var category in project.TopCategories())
                {
                    var template = project.FindTemplate(category.TemplateId);
                    if (template != null && !template.Relations) { placeCategory = category; break; }
                }
                if (placeCategory != null)
                {
                    placeOfPassage = new BinderItem { Kind = ItemKind.Sheet, Title = "Lieu de passage (sonde)", CategoryId = placeCategory.Id, TemplateId = placeCategory.TemplateId, Parent = project.Category(Project.KeySheets) };
                    project.Category(Project.KeySheets).Children.Add(placeOfPassage);
                    shell.Binder.Rebuild();
                    await Settle();
                    other = placeOfPassage;
                }
            }
            if (character != null)
            {
                shell.Binder.SelectItem(character.Id);
                await Settle();
                Check(shell.Sheet.GenealogyButtonVisibleForProbe, "fiche à relations : le bouton « Généalogie (F2) » est là");
                shell.Sheet.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F4, Source = shell.Sheet });
                await Settle();
                Check(shell.Sheet.PreviewOnForProbe, "F1 passe en mode wiki");
                shell.Sheet.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F4, Source = shell.Sheet });
                await Settle();
                Check(!shell.Sheet.PreviewOnForProbe, "…et F1 en sort");
                // Le clavier dans la Pile (29/10, Rémi) : F1 et F2 atteignent
                // quand même la fiche à l'écran, et F2 ne renomme plus rien.
                shell.Binder.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F4, Source = shell.Binder });
                await Settle();
                Check(shell.Sheet.PreviewOnForProbe, "F1 frappé dans la Pile bascule quand même le mode wiki de la fiche à l'écran");
                shell.Binder.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F4, Source = shell.Binder });
                await Settle();
                shell.Binder.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F2, Source = shell.Binder });
                await Settle();
                Check(shell.Sheet.GenealogyOnForProbe, "F2 frappé dans la Pile ouvre la généalogie (" + shell.Sheet.GenealogyStateForProbe + ")");
                shell.Binder.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F2, Source = shell.Binder });
                await Settle();
                Check(!shell.Sheet.GenealogyOnForProbe, "…et la referme");
                Check(string.IsNullOrEmpty(AppSettings.Gesture("rename")), "« Renommer » n'a plus de raccourci d'office (" + (AppSettings.Gesture("rename") ?? "aucun") + ")");
            }
            else Check(false, "une fiche à relations existe dans le projet d'exemple");
            if (other != null)
            {
                shell.Binder.SelectItem(other.Id);
                await Settle();
                Check(!shell.Sheet.GenealogyButtonVisibleForProbe, "fiche sans relations : pas de bouton Généalogie");
                Check(!SheetView.GenealogyAllowed(project, other) && SheetView.GenealogyAllowed(project, character), "une relation généalogique ne peut viser qu'une fiche à relations");
            }
            else Check(false, "une fiche sans relations existe dans le projet d'exemple");
            if (placeOfPassage != null)
            {
                shell.Binder.SelectItem(project.Category(Project.KeyWritings).Id);
                await Settle();
                project.Category(Project.KeySheets).Children.Remove(placeOfPassage);
                shell.Binder.Rebuild();
                await Settle();
            }

            // — L'objectif et la limite d'un écrit, le liseré rouge au tableau.
            var writings = project.Category(Project.KeyWritings);
            BinderItem loose = null;
            foreach (var child in writings.Children) if (child.Kind == ItemKind.Text && loose == null) loose = child;
            if (loose != null)
            {
                shell.Binder.SelectItem(loose.Id);
                await Settle();
                Check(shell.GoalSectionVisibleForProbe, "écrit ouvert : l'objectif et la limite sont dans le Général");
                var words = Marabook.Correction.TextStats.Compute(loose.Document.ToPlainText()).Words;
                shell.SetGoalForProbe(words + 10, TextGoal.Words, Math.Max(1, words - 1), TextGoal.Words);
                await Settle();
                Check(loose.Goal == words + 10 && loose.Limit == Math.Max(1, words - 1), "objectif et limite posés depuis le Général");
                Check(shell.GoalLabelForProbe.Contains("/ " + (words + 10).ToString("N0", CultureInfo.CurrentCulture)) && shell.GoalLabelForProbe.Contains("%"), "l'objectif se dit en part atteinte (" + shell.GoalLabelForProbe + ")");
                Check(words > 1 == shell.LimitLabelForProbe.Contains("dépassée"), "la limite dépassée se dit (" + shell.LimitLabelForProbe + ")");
                shell.Binder.SelectItem(writings.Id);
                await Settle();
                Border looseCard = null;
                foreach (var border in shell.Corkboard.GetVisualDescendants().OfType<Border>())
                    if (ReferenceEquals(border.Tag, loose)) { looseCard = border; break; }
                Check(looseCard != null && (words > 1) == ReferenceEquals(looseCard.BorderBrush, Chrome.Danger), "au tableau, la carte d'un écrit à limite dépassée est cerclée de rouge");
                loose.Goal = 0; loose.Limit = 0;
                shell.Corkboard.Refresh();
                await Settle();
                looseCard = null;
                foreach (var border in shell.Corkboard.GetVisualDescendants().OfType<Border>())
                    if (ReferenceEquals(border.Tag, loose)) { looseCard = border; break; }
                Check(looseCard != null && !ReferenceEquals(looseCard.BorderBrush, Chrome.Danger), "…sans limite, le liseré rouge disparaît");
            }
            else Check(false, "un écrit libre existe dans Écrits");

            // — Le catalogue de polices : les comptes de styles sans plantage, les exclues en bas.
            var crashed = false;
            var styled = 0;
            try { foreach (var entry in FontCatalog.Entries) if (FontCatalog.StyleCount(entry.Family) > 0) styled++; }
            catch (Exception) { crashed = true; }
            Check(!crashed && styled > 0, "les styles de chaque police se comptent sans faire tomber Skia (" + styled + " familles à styles)");
            var arial = FontCatalog.Find("Arial");
            Check(arial == null || FontCatalog.StyleCount(arial.Family) >= 2, "Arial compte au moins deux styles (" + (arial == null ? "absente" : FontCatalog.StyleCount(arial.Family).ToString()) + ")");
            var catalog = new FontCatalogTab();
            var victim = FontCatalog.Entries[0].Name;
            var wasExcluded = AppSettings.IsExcludedFont(victim);
            catalog.ToggleExcludeForProbe(victim);
            var names = catalog.RowNamesForProbe();
            var lastIndex = names.LastIndexOf(victim);
            Check(!wasExcluded ? lastIndex == names.Count - 1 || AppSettings.IsExcludedFont(names[names.Count - 1]) : lastIndex < names.Count - 1,
                "une police exclue passe en bas de la liste (" + victim + " en " + lastIndex + " sur " + names.Count + ")");
            catalog.ToggleExcludeForProbe(victim);
            Check(AppSettings.IsExcludedFont(victim) == wasExcluded, "…et revient à sa place une fois réintégrée");

            // — Les Préférences : un filet contrasté entre les sous-sections ; les facettes des styles.
            var prefs = new PreferencesDialog(shell, project);
            prefs.Show(shell);
            await Settle();
            prefs.Tabs.SelectedIndex = 1; // « Général » (« Projet » est passé devant, 21/11)
            await Settle();
            var dividers = 0;
            foreach (var border in prefs.GetVisualDescendants().OfType<Border>())
                if ("caption-divider".Equals(border.Tag)) dividers++;
            Check(dividers >= 2, "Préférences › Général : un fin filet sépare les sous-sections (" + dividers + ")");
            StylesPanel panel = null;
            for (var i = 0; i < prefs.Tabs.Items.Count && panel == null; i++)
            {
                prefs.Tabs.SelectedIndex = i;
                await Settle();
                panel = prefs.GetVisualDescendants().OfType<StylesPanel>().FirstOrDefault();
            }
            Check(panel != null && panel.FacetButtonsForProbe == 5 && panel.FacetForProbe == "Caractère", "styles globaux : cinq facettes en boutons, Caractère d'abord (" + (panel == null ? "panneau absent" : panel.FacetForProbe) + ")");
            if (panel != null)
            {
                panel.ShowFacetForProbe("Paragraphe");
                await Settle();
                Check(panel.FacetForProbe == "Paragraphe", "…un bouton montre sa facette");
                var scroller = panel.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(delegate(ScrollViewer s) { return s.Content is Border; });
                Check(scroller != null, "…dans une zone qui défile (rien ne passe sous le bord)");
            }
            prefs.Close();
            await Settle();
        }

        /// <summary>Les profils (1.1.0, 27/10) : sans profil tout est actif ;
        /// Éditeur·ice cache Fiches, Plans et sprints ; Écrivain·e cache l'onglet
        /// Gabarits & Format, les détails d'édition, les pages éditeur et les
        /// facettes PAO des styles ; Moi-même coche au détail. Le profil est
        /// remis tel qu'il était en sortant.</summary>
        private static async Task ProbeProfiles(MainWindow shell)
        {
            var before = AppSettings.Profile;
            var hiddenBefore = new List<string>(AppSettings.HiddenFeatures);
            try
            {
                Check(!Profiles.Chosen && Profiles.Enabled(Profiles.Sheets) && Profiles.Enabled(Profiles.BookFormat), "sans profil choisi, tout est actif");
                // 26/12 : l'Écrivain·e cache une fonction de plus, l'Univers, tant que cinq personnages ne l'ont pas ouvert.
                var writerHides = UniverseLock.Acquired ? 10 : 11; // 26/12 : + les repères d'impression
                Check(Profiles.HiddenBy(Profiles.Writer).Length == writerHides && Profiles.HiddenBy(Profiles.Publisher).Length == 4 && Profiles.HiddenBy(Profiles.Everything).Length == 0,
                    "les profils prédéfinis cachent " + writerHides + ", 4 et 0 fonctionnalités (l'Univers compte tant qu'il est verrouillé)");

                Profiles.Choose(Profiles.Publisher);
                await Settle();
                var rows = shell.Binder.TopRowsForProbe();
                var joined = string.Join(" | ", rows.ToArray());
                Check(!rows.Contains("Fiches") && !rows.Contains("Plans") && rows.Contains("Dictionnaire") && rows.Contains("Encyclopédie") && !rows.Contains("Structure"),
                    "profil Éditeur·ice : la Pile cache Fiches et Plans, garde Dictionnaire et l'Encyclopédie ; Structure, vidée, s'en va avec les Plans (24/12) (" + joined + ")");
                Check(!shell.SprintMenuShownForProbe && !shell.NewSheetMenuShownForProbe, "…Lancer un sprint et Nouvelle fiche sortent des menus");
                var sheet = FirstOfKind(shell.Project, ItemKind.Sheet);
                Check(sheet != null && !ItemTiles.IsLinkable(sheet), "…une fiche n'est plus liable (modules, tuiles de l'Accueil)");

                Profiles.Choose(Profiles.Writer);
                await Settle();
                rows = shell.Binder.TopRowsForProbe();
                Check(rows.Contains("Fiches") && rows.Contains("Plans") && shell.SprintMenuShownForProbe, "profil Écrivain·e : Fiches, Plans et sprint reviennent");
                var writings = shell.Project.Category(Project.KeyWritings);
                var book = writings.Children.Count > 1 ? writings.Children[1] : null;
                if (book != null) shell.Binder.SelectItem(book.Id, true);
                await Settle();
                var bookView = shell.BookViewPublic;
                Check(bookView.IsVisible && !bookView.FormatTabShownForProbe, "…l'onglet Gabarits & Format est caché");
                Check(!bookView.EditionDetailsShownForProbe, "…les détails de publication, de destination et commerciaux sont repliés");
                Check(!bookView.ExtraPageButtonsShownForProbe, "…plus de Nouvelle liminaire / page de fin / annexe");
                Check(bookView.StylesFacetCountForProbe == 2, "…les styles n'ont que Caractère et Paragraphe (" + bookView.StylesFacetCountForProbe + " facettes)");
                Check(!BookFlow.Enabled(book), "…les enchaînements de pages se taisent (le réglage du livre reste " + (book.Book == null || book.Book.FlowWarnings) + ")");
                Check(!ComposedRenderer.ShowWidowMarks, "…les marqueurs de veuves et d'orphelines se taisent");
                Check(!shell.Editor.WidowMarksButtonVisibleForProbe, "…et le bouton Veuves/Orphelines du ruban se cache (29/10)");

                // « Moi-même » hérite du profil quitté (2.0.0, 25/11) : venu d'Écrivain·e, il cache ce qu'Écrivain·e cachait.
                Profiles.Choose(Profiles.Custom);
                await Settle();
                Check(AppSettings.HiddenFeatures.SetEquals(Profiles.HiddenBy(Profiles.Writer)) && !bookView.FormatTabShownForProbe && shell.NewSheetMenuShownForProbe,
                    "profil Moi-même, venu d'Écrivain·e : il en hérite les cases (" + AppSettings.HiddenFeatures.Count + " décochées), le livre reste sans Gabarits & Format");
                Profiles.Choose(Profiles.Everything);
                Profiles.Choose(Profiles.Custom);
                Check(AppSettings.HiddenFeatures.Count == 0, "…venu de Cinglé·e : tout est coché");
                Profiles.SetHidden(Profiles.Sprints, true);
                await Settle();
                Check(bookView.FormatTabShownForProbe && !shell.SprintMenuShownForProbe && shell.NewSheetMenuShownForProbe && ComposedRenderer.ShowWidowMarks,
                    "profil Moi-même : décocher Sprints cache le sprint seul, le livre retrouve ses onglets, les marqueurs reviennent");
                Check(shell.Editor.WidowMarksButtonVisibleForProbe, "…et le bouton Veuves/Orphelines aussi");
                var chooser = new ProfileChooser(true);
                Check(chooser.Selected == Profiles.Custom && chooser.FeaturesButtonShownForProbe, "le sélecteur reprend le profil et propose « Choisir les fonctionnalités… » pour Moi-même");
                chooser.Select(Profiles.Everything, false);
                Check(!chooser.FeaturesButtonShownForProbe, "…le bouton se cache pour les autres profils");
                var features = new FeaturesWindow();
                features.Show();
                await Settle();
                var boxes = 0;
                foreach (var box in features.GetVisualDescendants().OfType<CheckBox>()) if (box.Tag is string && ((string)box.Tag).StartsWith("feature:")) boxes++;
                Check(boxes == Profiles.Features.Length, "la fenêtre des fonctionnalités liste une case par fonctionnalité (" + boxes + ")");
                features.Close();
                await Settle();

                // L'accueil du premier lancement : « Qui êtes-vous ? » à la place des projets, « Commencer » éteint tant que rien n'est choisi.
                var welcome = new WelcomeWindow(shell, true);
                welcome.Show();
                await Settle();
                var start = welcome.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => Equals(b.Tag, "profile-start"));
                var tiles = welcome.GetVisualDescendants().OfType<Border>().Count(b => b.Tag is string && ((string)b.Tag).StartsWith("profile:"));
                Check(welcome.ShowsProfileChoice && start != null && !start.IsEnabled && tiles == 4, "l'accueil du premier lancement montre les quatre profils et « Commencer » éteint");
                await ProbeProfileTiles(shell, welcome);
                welcome.Release();
                await Settle();
            }
            finally
            {
                AppSettings.Profile = before;
                Profiles.LoadHidden(hiddenBefore);
                Profiles.Notify();
                await Settle();
            }
        }

        /// <summary>Les profils en CHOIX DE DIFFICULTÉ (2.0.0, 25/11) : trois colonnes — banderole,
        /// image collée aux bords et à la banderole, nom, description, sept puces — et « Moi-même »
        /// en tuile-ligne dessous ; la tuile survolée s'agrandit ; cliquer « Moi-même » hérite du
        /// profil quitté ; sous un skin premium, tranche en S à la banderole et filet en orbite au
        /// survol seulement. MARABOOK_PROBE_SHOTS : profils-*.png.</summary>
        private static async Task ProbeProfileTiles(MainWindow shell, WelcomeWindow welcome)
        {
            var chooser = welcome.GetVisualDescendants().OfType<ProfileChooser>().FirstOrDefault();
            Check(chooser != null, "le sélecteur de profil est dans l'accueil");
            if (chooser == null) return;
            var columns = new[] { Profiles.Writer, Profiles.Publisher, Profiles.Everything };
            var good = 0;
            var detail = "";
            foreach (var key in columns)
            {
                var profile = Profiles.Find(key);
                Border frame = chooser.FrameForProbe(key), banner = chooser.BannerForProbe(key), clip = chooser.ClipForProbe(key);
                var picture = chooser.PictureForProbe(key);
                var said = banner == null ? "" : string.Join(" ", banner.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock block) { return block.Text; }));
                var perks = frame.GetVisualDescendants().OfType<DockPanel>().Count(delegate(DockPanel line) { return "profile-perk".Equals(line.Tag); });
                var texts = frame.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock block) { return block.Text; }).ToList();
                var at = picture == null || picture.Source == null ? default(Point?) : picture.TranslatePoint(new Point(0, 0), clip);
                var bannerAt = banner.TranslatePoint(new Point(0, 0), clip);
                // Collée à gauche, à droite et à la banderole ; jamais déformée (carrée) ; seul son bas peut être rogné, elle garde au moins 60 % de sa hauteur.
                var crop = chooser.CropForProbe(key);
                var glued = at.HasValue && bannerAt.HasValue && Math.Abs(at.Value.X) < 0.01 && Math.Abs(picture.Bounds.Width - clip.Bounds.Width) < 0.01
                    && Math.Abs(bannerAt.Value.Y) < 0.01 && Math.Abs(at.Value.Y - banner.Bounds.Height) < 0.01 && Math.Abs(picture.Bounds.Height - picture.Bounds.Width) < 0.5
                    && crop.Bounds.Height <= picture.Bounds.Height + 0.01 && crop.Bounds.Height >= picture.Bounds.Width * 0.6 - 1.5;
                var ok = said == "Difficulté : " + profile.Difficulty && glued && perks == 7 && texts.Contains(profile.Name) && texts.Contains(profile.Help) && banner.Background is Avalonia.Media.LinearGradientBrush;
                if (ok) good++;
                else detail += " [" + key + " : « " + said + " », image " + (picture == null ? "absente" : picture.Bounds.ToString()) + " dans " + clip.Bounds.Size + ", cadre de l'image " + crop.Bounds + ", à " + at + ", banderole à " + bannerAt + ", " + perks + " puces]";
            }
            Check(good == 3, "trois colonnes : banderole de difficulté en dégradé, image collée aux bords et à la banderole, nom, description, sept puces" + detail);
            Border first = chooser.FrameForProbe(columns[0]), second = chooser.FrameForProbe(columns[1]), third = chooser.FrameForProbe(columns[2]), own = chooser.FrameForProbe(Profiles.Custom);
            Check(Math.Abs(first.Bounds.Y - second.Bounds.Y) < 0.01 && Math.Abs(second.Bounds.Y - third.Bounds.Y) < 0.01 && first.Bounds.X < second.Bounds.X && second.Bounds.X < third.Bounds.X
                && Math.Abs(first.Bounds.Width - third.Bounds.Width) < 1.5 && Math.Abs(first.Bounds.Height - third.Bounds.Height) < 0.5,
                "…côte à côte, de même taille (" + first.Bounds.Size + " | " + second.Bounds.Size + " | " + third.Bounds.Size + ")");
            Check(own.Bounds.Y >= first.Bounds.Bottom && Math.Abs(own.Bounds.X - first.Bounds.X) < 0.01 && Math.Abs(own.Bounds.Right - third.Bounds.Right) < 0.5 && chooser.PictureForProbe(Profiles.Custom) == null,
                "« Moi-même » : une tuile-ligne dessous, de toute la largeur (" + own.Bounds.Width.ToString("0") + " px), sans image");
            var scroller = chooser.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();
            var shown = chooser.CropForProbe(columns[0]).Bounds.Height / chooser.CropForProbe(columns[0]).Bounds.Width;
            Check(scroller != null && (scroller.Extent.Height <= scroller.Viewport.Height + 0.5 || shown <= 0.61),
                "…les quatre profils tiennent dans la page sans défiler (image montrée à " + Math.Round(shown * 100) + " %, fenêtre de " + welcome.Bounds.Height.ToString("0") + " px" + (scroller == null ? "" : ", contenu " + scroller.Extent.Height.ToString("0.#") + " pour " + scroller.Viewport.Height.ToString("0.#")) + ")");

            // — le survol : la tuile s'agrandit, passe devant ; pas de filet hors des skins premium.
            var animationsBefore = AppSettings.Animations;
            string skinBefore = AppSettings.Skin, accentBefore = AppSettings.AccentColor;
            var darkBefore = AppSettings.DarkTheme;
            try
            {
                AppSettings.Animations = true;
                chooser.HoverForProbe(Profiles.Publisher, true);
                // L'agrandissement est une animation : on attend qu'elle soit arrivée, pas une durée (lot S, 30/12).
                await ProbeUntil(delegate { return Math.Abs(chooser.ScaleForProbe(Profiles.Publisher) - 1.03) < 0.001; }, 3000);
                chooser.OrbitForProbe(Profiles.Publisher).AdvanceForProbe();
                Check(Math.Abs(chooser.ScaleForProbe(Profiles.Publisher) - 1.03) < 0.001 && second.ZIndex == 1 && Math.Abs(chooser.ScaleForProbe(Profiles.Writer) - 1) < 0.001 && !chooser.OrbitForProbe(Profiles.Publisher).DrawnForProbe,
                    "survolée, une tuile s'agrandit (×" + chooser.ScaleForProbe(Profiles.Publisher).ToString("0.###") + ") et passe devant ses voisines ; pas de filet hors des skins premium");
                Shot(welcome, "profils-accueil.png");
                chooser.HoverForProbe(Profiles.Publisher, false);
                await ProbeUntil(delegate { return Math.Abs(chooser.ScaleForProbe(Profiles.Publisher) - 1) < 0.001 && second.ZIndex == 0; }, 3000);
                Check(Math.Abs(chooser.ScaleForProbe(Profiles.Publisher) - 1) < 0.001 && second.ZIndex == 0, "…quittée, elle reprend sa taille");

                // — le clic : l'anneau d'accent ; « Moi-même » hérite du profil quitté.
                chooser.Select(Profiles.Publisher, true);
                Check(AppSettings.Profile == Profiles.Publisher && chooser.RingShownForProbe(Profiles.Publisher) && !chooser.RingShownForProbe(Profiles.Writer), "cliquée, une tuile porte l'anneau d'accent");
                var widthBefore = chooser.PictureForProbe(Profiles.Publisher).Bounds.Width;
                chooser.Select(Profiles.Custom, true);
                await Settle();
                var featuresButton = own.GetVisualDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return "features-button".Equals(b.Tag); });
                var penName = welcome.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(delegate(TextBox b) { return "pen-name".Equals(b.Tag); });
                Check(featuresButton != null && featuresButton.IsVisible && penName != null && !penName.GetVisualAncestors().OfType<ScrollViewer>().Any(),
                    "« Choisir les fonctionnalités… » est au bout de la tuile « Moi-même » ; le nom de plume est au pied de la page, hors du défilement");
                Check(AppSettings.Profile == Profiles.Custom && AppSettings.HiddenFeatures.SetEquals(Profiles.HiddenBy(Profiles.Publisher)) && chooser.FeaturesButtonShownForProbe,
                    "cliquer « Moi-même » depuis Éditeur·ice : ses cases héritent de ce profil (" + string.Join(", ", AppSettings.HiddenFeatures.OrderBy(delegate(string k) { return k; })) + ")");
                Check(Math.Abs(chooser.PictureForProbe(Profiles.Publisher).Bounds.Width - widthBefore) < 0.01, "…et choisir une tuile ne déplace rien dans les autres");
                Shot(welcome, "profils-accueil-moi-meme.png");

                // — dans les Préférences : le même sélecteur, resserré.
                var compact = new ProfileChooser(true) { Margin = new Thickness(16) };
                var host = new Window { Width = 760, Height = 760, Content = new ScrollViewer { Content = compact }, Background = Chrome.RaisedBg, ShowInTaskbar = false };
                host.Show();
                for (var i = 0; i < 3; i++) await Settle();
                Check(compact.FrameForProbe(Profiles.Writer).Bounds.Width > 150 && compact.FrameForProbe(Profiles.Custom).Bounds.Y >= compact.FrameForProbe(Profiles.Writer).Bounds.Bottom, "dans les Préférences, les mêmes colonnes, resserrées");
                Shot(host, "profils-preferences.png");
                host.Close();
                await Settle();

                // — un skin premium : la tranche en S à la banderole, le filet en orbite au survol seulement.
                foreach (var id in new[] { Skins.MuseumFire, Skins.MuseumAscent })
                {
                    AppSettings.Skin = id;
                    AppSettings.AccentColor = null;
                    AppSettings.DarkTheme = Skins.DarkByDefault(id);
                    shell.ApplyAppearanceForProbe();
                    for (var i = 0; i < 4; i++) await Settle();
                    var premium = new WelcomeWindow(shell, true);
                    premium.Show();
                    for (var i = 0; i < 3; i++) await Settle();
                    var tiles = premium.GetVisualDescendants().OfType<ProfileChooser>().First();
                    var orbit = tiles.OrbitForProbe(Profiles.Everything);
                    orbit.AdvanceForProbe();
                    var atRest = orbit.DrawnForProbe;
                    tiles.HoverForProbe(Profiles.Everything, true);
                    await ProbeUntil(delegate { return Math.Abs(tiles.ScaleForProbe(Profiles.Everything) - 1.03) < 0.001; }, 3000);
                    orbit.AdvanceForProbe();
                    var hovered = orbit.DrawnForProbe;
                    Check(tiles.BannerForProbe(Profiles.Everything).Background is Avalonia.Media.DrawingBrush && !atRest && hovered && Math.Abs(tiles.ScaleForProbe(Profiles.Everything) - 1.03) < 0.001,
                        "skin premium « " + id + " » : la banderole porte la tranche en S, le filet en orbite ne tourne qu'au survol");
                    var ownOrbit = tiles.OrbitForProbe(Profiles.Custom);
                    tiles.HoverForProbe(Profiles.Custom, true);
                    await ProbeUntil(delegate { return tiles.ScaleForProbe(Profiles.Custom) > 1; }, 1200);
                    ownOrbit.AdvanceForProbe();
                    Check(ownOrbit.DrawnForProbe && tiles.ScaleForProbe(Profiles.Custom) > 1, "…« Moi-même » aussi s'agrandit et porte son filet");
                    tiles.HoverForProbe(Profiles.Custom, false);
                    Shot(premium, "profils-accueil-" + id + ".png");
                    tiles.HoverForProbe(Profiles.Everything, false);
                    await Settle();
                    orbit.AdvanceForProbe();
                    Check(!orbit.DrawnForProbe, "…quittée, la tuile éteint son filet");
                    premium.Release();
                    await Settle();
                }
            }
            finally
            {
                AppSettings.Animations = animationsBefore;
                AppSettings.Skin = skinBefore;
                AppSettings.AccentColor = accentBefore;
                AppSettings.DarkTheme = darkBefore;
                shell.ApplyAppearanceForProbe();
                for (var i = 0; i < 3; i++) await Settle();
            }
        }

        /// <summary>Le diagramme relationnel (1.1.0, 27/10) : le menu Édition › Fiches,
        /// le bouton de la fiche, la fenêtre et ses tuiles, déplacer une famille,
        /// créer une relation, fixer une réciproque, appliquer — le projet suit
        /// (génération de Mère, nature neuve au sélecteur), le livré revient.
        /// MARABOOK_RELATIONS_PNG : une photo de la fenêtre.</summary>
        private static async Task ProbeRelations(MainWindow shell)
        {
            var project = shell.Project;
            Check(shell.SheetsMenuShownForProbe, "le menu Édition › Fiches est là");
            BinderItem sheet = null;
            foreach (var item in project.AllItems())
                if (item.Kind == ItemKind.Sheet && SheetView.GenealogyAllowed(project, item)) { sheet = item; break; }
            if (sheet != null) shell.Binder.SelectItem(sheet.Id);
            await Settle();
            Check(sheet != null && shell.Sheet.RelationsEditorButtonVisibleForProbe, "la fiche montre le bouton du diagramme relationnel à côté de « Ajouter une relation »");

            var editor = new RelationsEditorWindow(project);
            editor.Show();
            await Settle();
            Check(editor.TileCountForProbe == 15, "le diagramme montre une tuile par famille (" + editor.TileCountForProbe + ")");
            var self = editor.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => Equals(b.Tag, "self-tile"));
            Check(self != null && self.IsVisible, "…et le Personnage au centre");
            // Les relations familiales de base sont statiques (1.1.1, Rémi) : elles ne
            // bougent pas, ne cèdent pas leur case, gardent leur réciproque.
            editor.MoveFamily("parent", RelationLane.Direct, 1, -2);
            Check(editor.SchemaForProbe.Find("Mère").Generation == -1 && editor.SchemaForProbe.Find("Père").Slot == 0, "une relation familiale de base ne se déplace pas (Père et Mère restent en -1)");
            editor.SelectForProbe("parent");
            await Settle();
            var staticNote = editor.GetVisualDescendants().OfType<Border>().Any(x => Equals(x.Tag, "relation-static"));
            var nameBoxes = editor.GetVisualDescendants().OfType<TextBox>().Where(x => (x.Tag as string ?? "").StartsWith("name:")).ToList();
            var hasRemove = FindButton(editor, "Supprimer la relation") != null;
            Check(staticNote && nameBoxes.Count == 3 && nameBoxes.All(x => x.IsReadOnly) && !hasRemove, "…le rail la montre en lecture seule, sans « Supprimer » (" + nameBoxes.Count + " champs)");
            Shot(editor, "diagramme-relation-fixe.png");
            editor.MoveFamily("double", RelationLane.Side, 2, 1);
            Check(editor.SchemaForProbe.Find("Doppelgänger").Generation == 1 && editor.SchemaForProbe.Find("Doppelgänger").Slot == 2, "déplacer une relation libre : elle change de génération et de case");
            var amantSlot = editor.SchemaForProbe.Find("Amant").Slot; var exSlot = editor.SchemaForProbe.Find("Ex").Slot;
            editor.MoveFamily("ex", RelationLane.Partner, amantSlot, 0);
            Check(editor.SchemaForProbe.Find("Ex").Slot == amantSlot && editor.SchemaForProbe.Find("Amant").Slot == exSlot,
                "poser une famille sur une case occupée : les deux s'échangent");
            editor.MoveFamily("ex", RelationLane.Partner, editor.SchemaForProbe.Find("Mari").Slot, 0);
            Check(editor.SchemaForProbe.Find("Ex").Slot == amantSlot, "…sauf sur la case d'une relation familiale de base");
            var family = editor.CreateFamily(RelationLane.Other, 0, 1);
            Check(editor.SchemaForProbe.OfFamily(family).Count == 1 && editor.SelectedForProbe == family && editor.TileCountForProbe == 16, "une relation neuve : une tuile de plus, choisie");
            editor.SetReciprocal(family, "double");
            Check(editor.SchemaForProbe.OfFamily(family)[0].Reciprocal == "double" && editor.SchemaForProbe.Find("Doppelgänger").Reciprocal == family, "la réciproque se fixe dans les deux sens");
            editor.SetReciprocal(family, family);
            Check(editor.SchemaForProbe.Find("Doppelgänger").Reciprocal == "double", "…et se défait : Doppelgänger se répond de nouveau à lui-même");
            editor.SetReciprocal(family, "cousin");
            Check(editor.SchemaForProbe.Find("Cousin").Reciprocal == "cousin" && editor.SchemaForProbe.OfFamily(family)[0].Reciprocal == family, "la réciproque d'une relation familiale de base ne se prend pas");
            var png = Environment.GetEnvironmentVariable("MARABOOK_RELATIONS_PNG");
            if (!string.IsNullOrEmpty(png))
            {
                await Settle(); // les tuiles redessinées veulent une passe de mise en page avant la photo
                try
                {
                    var size = new PixelSize((int)editor.Bounds.Width, (int)editor.Bounds.Height);
                    using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96, 96)))
                    {
                        bitmap.Render(editor);
                        bitmap.Save(png);
                    }
                }
                catch (Exception error) { Console.WriteLine("  (photo du diagramme : " + error.Message + ")"); }
            }
            var applied = await editor.ApplyForProbe();
            await Settle();
            Check(applied && project.RelationSchema.Find("Doppelgänger") != null && project.RelationSchema.Find("Doppelgänger").Generation == 1
                && project.RelationSchema.Find("Mère").Lane == RelationLane.Direct, "appliquer : le schéma du projet suit (Doppelgänger en +1, Mère toujours en ligne directe)");
            shell.AdoptRelationSchemaForProbe();
            Check(RelationKinds.GenerationOf("Doppelgänger") == 1 && RelationKinds.LaneOf("Père") == RelationLane.Direct, "…et les statiques du projet ouvert répondent avec lui");
            Check(new List<string>(project.AllRelationKinds()).Contains("Nouvelle relation"), "la relation neuve se propose au sélecteur des fiches");
            // Un schéma remanié avant la 1.1.1 : les relations familiales reviennent à leur place.
            var old = RelationSchema.Defaults();
            foreach (var kind in old.OfFamily("uncle")) kind.Generation = -2;
            foreach (var kind in old.OfFamily("parent")) kind.Lane = RelationLane.Side;
            old.Kinds.RemoveAll(k => k.Family == "cousin");
            Check(old.RestoreStatic() && old.Find("Oncle").Generation == -1 && old.Find("Mère").Lane == RelationLane.Direct && old.Find("Cousine") != null && !old.RestoreStatic(),
                "un schéma remanié avant la 1.1.1 : oncles, parents et cousins reviennent à leur place livrée");
            project.RelationSchema = RelationSchema.Defaults();
            shell.AdoptRelationSchemaForProbe();
            Check(RelationKinds.GenerationOf("Doppelgänger") == 0, "le schéma livré remis : Doppelgänger en 0");
            if (!editor.IsVisible) { } else editor.Close();
            await Settle();

            // — Les bandes extensibles (27/10 soir) : une colonne de plus, puis de moins.
            var editor2 = new RelationsEditorWindow(project);
            editor2.Show();
            await Settle();
            var sideBefore = editor2.BandSizeForProbe(RelationLane.Side);
            editor2.AddColumn(RelationLane.Side);
            Check(editor2.BandSizeForProbe(RelationLane.Side) == sideBefore + 1, "« + » sur une bande : une colonne de plus (" + editor2.BandSizeForProbe(RelationLane.Side) + ")");
            editor2.MoveFamily("double", RelationLane.Side, sideBefore, 0);
            editor2.RemoveColumn(RelationLane.Side);
            Check(editor2.BandSizeForProbe(RelationLane.Side) == sideBefore + 1, "…occupée, la colonne ne se retire pas");
            editor2.MoveFamily("double", RelationLane.Side, 0, 2);
            editor2.RemoveColumn(RelationLane.Side);
            Check(editor2.BandSizeForProbe(RelationLane.Side) == sideBefore, "…vide, elle se retire");
            editor2.Close();
            await Settle();

            // — La généalogie en vue (27/10 soir) : F2 remplace les papers, les
            // parents joints par un trait, les enfants pendus à un bus.
            if (sheet != null)
            {
                var added = new List<SheetRelation>
                {
                    new SheetRelation { Kind = "Père", Name = "Lirin (sonde)" },
                    new SheetRelation { Kind = "Mère", Name = "Hesina (sonde)" },
                    new SheetRelation { Kind = "Frère", Name = "Tien (sonde)" },
                    new SheetRelation { Kind = "Partenaire", Name = "Syl (sonde)" },
                    new SheetRelation { Kind = "Fils", Name = "Oroden (sonde)" },
                    new SheetRelation { Kind = "Fille", Name = "Rock (sonde)" },
                    new SheetRelation { Kind = "Mentor", Name = "Dalinar (sonde)" }
                };
                sheet.Relations.AddRange(added);
                shell.Binder.SelectItem(sheet.Id);
                await Settle();
                shell.Sheet.ToggleGenealogyForProbe();
                var view = shell.Sheet.GenealogyForProbe;
                // Ouvert depuis la fiche : les liens se tracent à partir du personnage (1.1.1) —
                // si les animations sont permises (Préférences › Général).
                Check(view.AnimatingForProbe == AppSettings.Animations, "ouvrir l'arbre depuis la fiche lance le tracé progressif des liens (animations " + (AppSettings.Animations ? "permises" : "coupées") + ")");
                await Settle();
                Check(shell.Sheet.GenealogyOnForProbe, "F2 : la généalogie prend la place des papers de la fiche (" + shell.Sheet.GenealogyStateForProbe + ")");
                view.SetProgressForProbe(0.4);
                var partial = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Line>().ToList();
                var hidden = partial.Count(l => !l.IsVisible);
                view.SetProgressForProbe(1);
                Check(hidden > 0 && partial.All(l => l.IsVisible), "…à mi-course les liens lointains attendent, à la fin tous sont tracés (" + hidden + " en attente sur " + partial.Count + ")");
                var tiles = view.GetVisualDescendants().OfType<Border>().Count(b => Equals(b.Tag, "genealogy-node"));
                var lines = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Line>().Count();
                Check(tiles >= sheet.Relations.Count && view.GetVisualDescendants().OfType<Border>().Any(b => Equals(b.Tag, "genealogy-self")), "…une tuile par relation (au moins : les fiches liées en amènent d'autres, 1.1.1) et le personnage (" + tiles + ")");
                // Père–Mère : union, branche, bus, deux pieds (le personnage, Frère) = 5 ; personnage–partenaire : union double, branche, bus, deux pieds (Fils, Fille) = 6.
                Check(lines >= 11, "…les traits d'union, branches, bus et pieds sont dessinés (" + lines + " traits)");
                // L'arbre est centré dans la page et se déplace comme une carte de Mental-O (1.1.1).
                var port = view.ViewportSizeForProbe; var content = view.ContentSizeForProbe; var at = view.OriginForProbe;
                var centered = content.Width > port.Width - 260 || Math.Abs(at.X - port.Width / 2) <= 1;
                var middle = content.Height > port.Height - 56 || Math.Abs(at.Y + content.Height / 2 - port.Height / 2) <= 1;
                Check(port.Width > 0 && centered && middle, "l'arbre est centré dans la page (origine " + at.X.ToString("0") + " × " + at.Y.ToString("0") + ", page " + port.Width.ToString("0") + " × " + port.Height.ToString("0") + ", arbre " + content.Width.ToString("0") + " × " + content.Height.ToString("0") + ")");
                view.PanForProbe(40, -25);
                view.Refresh();
                Check(Math.Abs(view.OriginForProbe.X - at.X - 40) < 0.5 && Math.Abs(view.OriginForProbe.Y - at.Y + 25) < 0.5 && !view.AnimatingForProbe, "déplacée, la vue reste où on l'a mise quand l'arbre se redessine — sans rejouer le tracé");
                view.Load(project, sheet);
                Check(Math.Abs(view.OriginForProbe.X - at.X) < 0.5 && !view.AnimatingForProbe, "passer d'un arbre à l'autre recentre, sans tracé progressif");
                {
                    var savedAnimations = AppSettings.Animations;
                    AppSettings.Animations = false;
                    view.Load(project, sheet, true);
                    Check(!view.AnimatingForProbe, "animations coupées dans les Préférences : pas de tracé progressif");
                    AppSettings.Animations = savedAnimations;
                }
                // Une étape manquante de la ligne directe : la case grise « ??? » ; un lien du même niveau : sa teinte.
                var kept = new List<SheetRelation>(sheet.Relations);
                sheet.Relations.Clear();
                sheet.Relations.Add(new SheetRelation { Kind = "Grand-père", Name = "Zenxix (sonde)" });
                sheet.Relations.Add(new SheetRelation { Kind = "Cousine", Name = "Vexa (sonde)" });
                sheet.Relations.Add(new SheetRelation { Kind = "Mari", Name = "Orin (sonde)" });
                view.Refresh();
                await Settle();
                var gaps = view.GetVisualDescendants().OfType<Border>().Where(b => Equals(b.Tag, "genealogy-missing")).ToList();
                var gapTexts = gaps.SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>()).Select(t => t.Text).ToList();
                Check(gaps.Count == 1 && gapTexts.Contains("???") && gapTexts.Contains("parent"), "grand-père sans parents connus : une case grise « ??? », nature « parent » (" + string.Join(" / ", gapTexts) + ")");
                var dashes = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Line>().Where(l => Equals(l.Tag, "genealogy-dashed")).ToList();
                // 2.0.0 : la cousine n'est plus un lien « non rattaché » — c'est un lien du même niveau, plein, dans la teinte des cousins.
                var cousinLines = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Line>().Where(l => Equals(l.Tag, "genealogy-bond:cousin")).ToList();
                Check(dashes.Count == 0 && cousinLines.Count >= 1 && cousinLines.All(l => l.StrokeThickness >= 1.6 && l.Opacity >= 0.9 && l.StrokeDashArray == null), "la cousine sans oncle ni tante connus tient au personnage par un lien plein, celui des cousins (" + cousinLines.Count + " traits, " + dashes.Count + " tirets)");
                var unionLines = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Line>().Count(l => Equals(l.Tag, "genealogy-bond:spouse") && Math.Abs(l.StartPoint.Y - l.EndPoint.Y) < 0.5 && Math.Abs(l.StartPoint.Y - (view.SelfCenterForProbe.Y - view.OriginForProbe.Y)) < 4.5);
                Check(unionLines == 1, "le personnage et son mari : UN trait d'union, plus de double lien (" + unionLines + ")");
                Check(view.GetVisualDescendants().OfType<Border>().Any(b => Equals(b.Tag, "genealogy-legend") && b.IsVisible), "la légende du code couleur est affichée");
                sheet.Relations.Clear();
                sheet.Relations.AddRange(kept);
                view.Load(project, sheet);
                await Settle();
                await GenealogyShots();
                // Les liens de parenté et les sections personnalisées se jouaient ici : ce sont les cibles
                // « genealogie » et « sections », juste après celle-ci (lot S, 30/12).
                {
                    // Le fond de l'arbre suit le thème sombre, même avec « papier blanc malgré le mode sombre » (1.1.1).
                    var wasDark = Chrome.Dark; var wasWhite = AppSettings.WhitePaperInDark;
                    AppSettings.WhitePaperInDark = true;
                    Chrome.Toggle(true);
                    view.OnThemeChanged();
                    await Settle();
                    var ground = view.Background as Avalonia.Media.ISolidColorBrush;
                    var paperStaysWhite = Chrome.PaperBg.Color.R == 0xFF;
                    Check(paperStaysWhite && ground != null && ground.Color.R < 0x40 && ground.Color.G < 0x40 && ground.Color.B < 0x40,
                        "mode sombre + papier blanc : le fond de l'arbre est sombre (" + (ground == null ? "?" : Chrome.Hex(ground.Color)) + "), le papier reste blanc");
                    var darkPng = Environment.GetEnvironmentVariable("MARABOOK_GENEALOGY_DARK_PNG");
                    if (!string.IsNullOrEmpty(darkPng))
                    {
                        try
                        {
                            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)view.Bounds.Width, (int)view.Bounds.Height), new Vector(96, 96)))
                            {
                                bitmap.Render(view);
                                bitmap.Save(darkPng);
                            }
                        }
                        catch (Exception error) { Console.WriteLine("  (photo de la généalogie sombre : " + error.Message + ")"); }
                    }
                    AppSettings.WhitePaperInDark = wasWhite;
                    Chrome.Toggle(wasDark);
                    view.OnThemeChanged();
                    await Settle();
                }
                var genealogyPng = Environment.GetEnvironmentVariable("MARABOOK_GENEALOGY_PNG");
                if (!string.IsNullOrEmpty(genealogyPng))
                {
                    try
                    {
                        var size = new PixelSize((int)view.Bounds.Width, (int)view.Bounds.Height);
                        using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96, 96)))
                        {
                            bitmap.Render(view);
                            bitmap.Save(genealogyPng);
                        }
                    }
                    catch (Exception error) { Console.WriteLine("  (photo de la généalogie : " + error.Message + ")"); }
                }
                shell.Sheet.ToggleGenealogyForProbe();
                await Settle();
                Check(!shell.Sheet.GenealogyOnForProbe, "F2 encore : les papers reviennent");
                foreach (var relation in added) sheet.Relations.Remove(relation);
                shell.Binder.SelectItem(sheet.Id);
                await Settle();
            }
        }

        /// <summary>Les ONGLETS de la 1.1.0 (28/10) : la rangée visible à la
        /// hauteur de la barre de recherche de la Pile, l'onglet actif qui
        /// suit la Pile, Ctrl+T (Accueil dans un onglet neuf), activer,
        /// « Ouvrir dans un nouvel onglet », suivant/précédent cycliques,
        /// Ctrl+W, le plafond (le « + » s'éteint, Ctrl+T se tait, la Pile ne
        /// propose plus), la rangée retenue par le projet, la bascule du
        /// réglage. MARABOOK_TABS_CAPTURE=<png> enregistre la fenêtre pleine
        /// d'onglets.</summary>
        private static async Task ProbeTabs(MainWindow shell)
        {
            var enabledBefore = AppSettings.TabsEnabled;
            var maxBefore = AppSettings.MaxTabs;
            try
            {
                AppSettings.TabsEnabled = true;
                AppSettings.MaxTabs = 10;
                shell.ApplyTabsSettingsForProbe();
                await Settle();
                var strip = shell.TabStripForProbe;
                var tabs = shell.TabsForProbe;
                var project = shell.Project;
                Check(strip != null && strip.IsVisible, "la rangée d'onglets est visible quand le réglage est actif");
                var bar = shell.Binder.SearchBarForTabs;
                Check(bar != null && Math.Abs(strip.Bounds.Height - bar.Bounds.Height) < 1.5,
                    "…à la hauteur de la barre de recherche de la Pile (" + strip.Bounds.Height.ToString("0") + " / " + (bar == null ? 0 : bar.Bounds.Height).ToString("0") + " px)");
                var text = FirstTitled(project, "Chapitre premier") ?? FirstOfKind(project, ItemKind.Text); // un écrit à deux paragraphes (la position gardée)
                shell.Binder.SelectItem(text.Id, true);
                await Settle();
                Check(tabs.Count >= 1 && tabs.ActiveItemId == text.Id, "l'onglet actif suit ce que la Pile ouvre (" + tabs.Count + " onglet(s))");
                Check(strip.TitlesForProbe().Count == tabs.Count && strip.ActiveIndexForProbe == tabs.ActiveIndex && strip.TitlesForProbe()[tabs.ActiveIndex] == text.Title,
                    "la rangée reflète le modèle, titre compris (" + string.Join(" | ", strip.TitlesForProbe().ToArray()) + ")");
                var baseline = tabs.Count;
                var home = project.Category(Project.KeyHome);
                shell.OpenNewTabForProbe();
                await Settle();
                Check(tabs.Count == baseline + 1 && tabs.ActiveIndex == tabs.Count - 1 && tabs.ActiveItemId == home.Id && shell.CurrentForProbe == home,
                    "Ctrl+T ouvre l'Accueil dans un onglet neuf, en bout de rangée, actif, et la vue le montre");
                shell.ActivateTabForProbe(0);
                await Settle();
                Check(tabs.ActiveIndex == 0 && shell.CurrentForProbe == text && strip.ActiveIndexForProbe == 0, "activer un onglet rouvre son élément dans la vue, la Pile suit");
                // La position gardée par onglet (28/10, Rémi) : le caret posé
                // loin du début revient au même endroit après un aller-retour.
                var composed = shell.Composed;
                composed.PlaceCaret(0, 5, false);
                await Settle();
                shell.ActivateTabForProbe(1);
                await Settle();
                Check(tabs[0].HasPosition && tabs[0].Paragraph == 0 && tabs[0].Offset == 5, "quitter un onglet retient le caret de son écrit (" + tabs[0].Paragraph + ":" + tabs[0].Offset + ")");
                shell.ActivateTabForProbe(0);
                await Settle();
                await Settle();
                int backParagraph, backOffset;
                composed.GetCaret(out backParagraph, out backOffset);
                Check(shell.CurrentForProbe == text && backParagraph == 0 && backOffset == 5, "…et le retrouve au retour (" + backParagraph + ":" + backOffset + ")");
                shell.Binder.SelectItem(home.Id, true);
                await Settle();
                Check(!tabs[0].HasPosition, "la Pile ouvre autre chose dans l'onglet : la position retenue tombe");
                shell.Binder.SelectItem(text.Id, true);
                await Settle();
                var sheet = FirstOfKind(project, ItemKind.Sheet);
                shell.OpenInNewTabForProbe(sheet);
                await Settle();
                Check(tabs.Count == baseline + 2 && tabs.ActiveIndex == tabs.Count - 1 && shell.CurrentForProbe == sheet,
                    "« Ouvrir dans un nouvel onglet » ajoute en bout de rangée et montre l'élément");
                shell.NextTabForProbe();
                await Settle();
                Check(tabs.ActiveIndex == 0 && shell.CurrentForProbe == text, "Onglet suivant depuis le dernier revient au premier et le montre");
                shell.PreviousTabForProbe();
                await Settle();
                Check(tabs.ActiveIndex == tabs.Count - 1 && shell.CurrentForProbe == sheet, "Onglet précédent depuis le premier va au dernier");
                // Ctrl+Maj+Droite / Gauche (31/10, Rémi) : l'onglet voisin, en tunnel sur la fenêtre.
                // Le modificateur de commande du système (⌘ sur Mac, 1/11 : la sonde des runners Mac).
                shell.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right, KeyModifiers = Ui.Command | Avalonia.Input.KeyModifiers.Shift, Source = shell });
                await Settle();
                Check(tabs.ActiveIndex == 0 && shell.CurrentForProbe == text, "Ctrl+Maj+Droite passe à l'onglet suivant (31/10)");
                shell.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Left, KeyModifiers = Ui.Command | Avalonia.Input.KeyModifiers.Shift, Source = shell });
                await Settle();
                Check(tabs.ActiveIndex == tabs.Count - 1 && shell.CurrentForProbe == sheet, "…Ctrl+Maj+Gauche à l'onglet précédent");
                // Le glisser-déposer (31/10) : le premier onglet déposé en fin de rangée.
                var rowStrip = shell.TabStripForProbe;
                var titlesBefore = rowStrip.TitlesForProbe();
                var activeBefore = tabs.ActiveItemId;
                rowStrip.MoveForProbe(0, titlesBefore.Count);
                await Settle();
                var titlesAfter = rowStrip.TitlesForProbe();
                Check(titlesAfter.Count == titlesBefore.Count && titlesAfter[titlesAfter.Count - 1] == titlesBefore[0] && tabs.ActiveItemId == activeBefore && shell.CurrentForProbe == sheet && project.OpenTabs[project.OpenTabs.Count - 1] == tabs[tabs.Count - 1].ItemId,
                    "déposer le premier onglet en fin de rangée le déplace, l'actif reste l'actif, le projet retient l'ordre (" + string.Join(" | ", titlesAfter.ToArray()) + ")");
                rowStrip.MoveForProbe(titlesAfter.Count - 1, 0);
                await Settle();
                Check(string.Join("|", rowStrip.TitlesForProbe().ToArray()) == string.Join("|", titlesBefore.ToArray()), "…et le ramener devant rend l'ordre initial");
                shell.CloseActiveTabForProbe();
                await Settle();
                Check(tabs.Count == baseline + 1 && tabs.ActiveItemId == home.Id && shell.CurrentForProbe == home, "Ctrl+W ferme l'actif ; son voisin de gauche prend la vue (l'Accueil)");
                Check(project.OpenTabs.Count == tabs.Count && project.ActiveTab == tabs.ActiveIndex && project.OpenTabs[project.ActiveTab] == home.Id,
                    "le projet retient la rangée et l'actif, sans attendre (.plot v42)");

                AppSettings.MaxTabs = 5;
                shell.ApplyTabsSettingsForProbe();
                await Settle();
                Check(tabs.Limit == 5 && strip.PlusEnabledForProbe, "le plafond suit le réglage (5), le « + » reste allumé sous le plafond");
                var guard = 0;
                while (tabs.CanOpen && guard++ < 10) shell.OpenInNewTabForProbe(text);
                await Settle();
                Check(tabs.Count == 5 && !strip.PlusEnabledForProbe, "au plafond : cinq onglets, le « + » s'éteint");
                shell.OpenNewTabForProbe();
                await Settle();
                Check(tabs.Count == 5, "…Ctrl+T n'ouvre plus rien (un mot le dit)");
                Check(shell.Binder.CanOpenTab != null && !shell.Binder.CanOpenTab(), "…et la Pile ne propose plus « Ouvrir dans un nouvel onglet »");
                Check(strip.TabWidthForProbe >= TabStrip.TabMinWidth && strip.TabWidthForProbe <= TabStrip.TabMaxWidth, "les onglets se partagent la place entre 48 et 220 px (" + strip.TabWidthForProbe.ToString("0") + " px)");
                var capture = Environment.GetEnvironmentVariable("MARABOOK_TABS_CAPTURE");
                if (!string.IsNullOrEmpty(capture)) shell.CaptureForProbe(capture);
                AppSettings.MaxTabs = 30;
                shell.ApplyTabsSettingsForProbe();
                await Settle();
                Check(tabs.Count == 5 && strip.PlusEnabledForProbe, "relever le plafond rallume le « + » sans toucher à la rangée");
                shell.ActivateTabForProbe(4);
                AppSettings.MaxTabs = 5; // 30 → 5 : rien à fermer (5 ouverts) ; puis une rangée serrée
                shell.ApplyTabsSettingsForProbe();
                shell.OpenInNewTabForProbe(sheet); // refusé : plein
                AppSettings.MaxTabs = 30;
                shell.ApplyTabsSettingsForProbe();
                shell.OpenInNewTabForProbe(sheet); // 6 onglets, l'actif est le dernier
                await Settle();
                AppSettings.MaxTabs = 5;
                shell.ApplyTabsSettingsForProbe();
                await Settle();
                Check(tabs.Count == 5 && tabs.ActiveItemId == sheet.Id && shell.CurrentForProbe == sheet, "abaisser le plafond sous la rangée ferme par la droite en épargnant l'actif");

                AppSettings.TabsEnabled = false;
                shell.ApplyTabsSettingsForProbe();
                await Settle();
                Check(!strip.IsVisible && tabs.Count == 0 && project.OpenTabs.Count == 0, "réglage éteint : la rangée se retire, plus d'onglet, rien d'écrit dans le projet");
                shell.OpenNewTabForProbe();
                await Settle();
                Check(tabs.Count == 0 && shell.CurrentForProbe == sheet, "…et Ctrl+T se tait");
                shell.Binder.SelectItem(text.Id, true);
                await Settle();
                Check(tabs.Count == 0 && shell.CurrentForProbe == text, "…la Pile ouvre toujours, sans onglet");
                AppSettings.TabsEnabled = true;
                shell.ApplyTabsSettingsForProbe();
                await Settle();
                Check(strip.IsVisible && tabs.Count == 1 && tabs.ActiveItemId == text.Id, "rallumé : un onglet, celui de l'élément ouvert");
            }
            finally
            {
                AppSettings.TabsEnabled = enabledBefore;
                AppSettings.MaxTabs = maxBefore;
                shell.ApplyTabsSettingsForProbe();
            }
        }

        /// <summary>Le GRAPHE RELATIONNEL (1.1.0, 28/10) : l'entrée de la Pile
        /// et du menu, l'ouverture sous le voile puis le calcul (nœuds, liens),
        /// les filtres par nature, la recherche, la sélection (le Général
        /// suit) et le voisinage, un nœud tiré (position épinglée, projet
        /// sale), la matrice des présences et l'hygiène, l'export SVG, la Pile
        /// qui reprend la main, le profil Éditeur·ice qui cache tout.
        /// MARABOOK_GRAPH_CAPTURE=<png> enregistre la fenêtre sur la carte.</summary>
        private static async Task ProbeGraph(MainWindow shell)
        {
            var before = AppSettings.Profile;
            var hiddenBefore = new List<string>(AppSettings.HiddenFeatures);
            try
            {
                AppSettings.Profile = null;
                Profiles.Notify();
                await Settle();
                var project = shell.Project;
                Check(shell.Binder.GraphRowShownForProbe, "la Pile offre « Gros Graph » dans Encyclopédie");
                Check(shell.GraphMenuShownForProbe, "…et le menu Édition › Fiches aussi");
                var view = shell.GraphViewForProbe;
                // La démo ne nomme pas ses personnages dans ses chapitres : un
                // paragraphe de plus dans un écrit fermé, pour avoir des présences.
                var chapterTwo = FirstTitled(project, "Chapitre deux");
                if (chapterTwo != null)
                {
                    var paragraph = new TextParagraph();
                    paragraph.Runs.Add(new TextRun { Text = "Keira Varenh croisa Le marabout sur la grève. Keira ne dit rien." });
                    chapterTwo.Document.Paragraphs.Add(paragraph);
                }
                // Un portrait sur Keira : sa pastille doit le montrer (28/10).
                var keiraSheet = FirstTitled(project, "Keira");
                if (keiraSheet != null && keiraSheet.ImageId == null) keiraSheet.ImageId = project.AddImage(ProbePng(), ".png");
                shell.ShowGraphForProbe();
                Check(view.IsVisible && view.LoaderShownForProbe, "ouvrir le graphe montre la vue et son voile de chargement");
                await view.LoadingForProbe;
                await Settle();
                Check(!view.LoaderShownForProbe && view.NodeCountForProbe > 0 && view.EdgeCountForProbe > 0,
                    "le calcul finit, le voile tombe : " + view.NodeCountForProbe + " nœuds, " + view.EdgeCountForProbe + " liens");
                var keira = FirstTitled(project, "Keira");
                var graph = view.GraphForProbe;
                Check(keira != null && graph.Node(keira.Id) != null && graph.Node(keira.Id).Presence > 0, "Keira est un nœud, présente dans au moins un écrit");
                Check(keira != null && view.NodeShowsPortraitForProbe(keira.Id), "la pastille d'une fiche à image montre son portrait (28/10)");
                var marabout = FirstTitled(project, "Le marabout");
                Check(marabout != null && !view.NodeShowsPortraitForProbe(marabout.Id), "…une fiche sans image garde son symbole ou l'icône d'office");
                Check(shell.CurrentForProbe != null && shell.CurrentForProbe.Id == MainWindow.GraphItemId && shell.TabsForProbe.ActiveItemId == MainWindow.GraphItemId
                    && shell.TabStripForProbe.TitlesForProbe()[shell.TabsForProbe.ActiveIndex] == "Gros Graph",
                    "le graphe est une page (28/10) : élément courant, sélection de la Pile, onglet actif à son nom (« Gros Graph »)");

                // Les défauts (31/10, Rémi) : la Structure seule (relations,
                // liens, tags) entre fiches ; l'Écriture (écrits, présences…) se coche.
                Check(shell.InspectorAvailableForProbe, "sur la page du graphe, l'onglet Général du rail est disponible (31/10, Rémi : il restait grisé comme une racine)");
                Check(shell.GraphToolsInInspectorForProbe && view.TypeFilterCountForProbe == project.SheetCategories.Count,
                    "les outils de la Carte sont dans le Général du rail, avec une case de filtre par catégorie de fiche (" + view.TypeFilterCountForProbe + ")");
                var sheetsOnly = view.ShownNodeCountForProbe;
                var shownStructure = view.ShownEdgeCountForProbe;
                view.ToggleTextsForProbe(true);
                view.ToggleKindForProbe(GraphEdgeKind.Presence, true);
                await Settle();
                var shownAll = view.ShownEdgeCountForProbe;
                Check(view.ShownNodeCountForProbe > sheetsOnly && shownAll > shownStructure, "cocher Écrits et Présences ajoute les écrits et leurs liens de présence (" + shownAll + " > " + shownStructure + ")");
                view.ToggleKindForProbe(GraphEdgeKind.Presence, false);
                await Settle();
                Check(view.ShownEdgeCountForProbe < shownAll, "décocher Présences retire ses liens de la carte (" + view.ShownEdgeCountForProbe + " < " + shownAll + ")");
                view.ToggleKindForProbe(GraphEdgeKind.Presence, true);
                await Settle();
                Check(view.ShownEdgeCountForProbe == shownAll, "…recocher les rend");
                // Le filtre par type de fiche (31/10) : décocher la catégorie de Keira la cache.
                var withKeira = view.ShownNodeCountForProbe;
                view.ShowCategoryForProbe(keira.CategoryId, false);
                await Settle();
                Check(view.ShownNodeCountForProbe < withKeira && !view.NodeShownForProbe(keira.Id), "décocher une catégorie dans « Filtre par type de fiche » cache ses fiches (" + view.ShownNodeCountForProbe + " < " + withKeira + ")");
                view.ShowCategoryForProbe(keira.CategoryId, true);
                await Settle();
                Check(view.ShownNodeCountForProbe == withKeira && view.NodeShownForProbe(keira.Id), "…la recocher les rend");

                view.SearchForProbe("Keira");
                await Settle();
                Check(view.LitNodeCountForProbe >= 1 && view.LitNodeCountForProbe < view.ShownNodeCountForProbe, "la recherche garde en lumière les nœuds qui répondent (" + view.LitNodeCountForProbe + " sur " + view.ShownNodeCountForProbe + ")");
                view.SearchForProbe("");
                await Settle();

                view.SelectForProbe(keira.Id);
                await Settle();
                Check(view.SelectedForProbe == keira.Id && shell.InspectorTitle == keira.Title, "cliquer un nœud le sélectionne et le Général le montre (" + shell.InspectorTitle + ")");
                Check(!shell.GraphToolsInInspectorForProbe, "…à la place des outils de la carte, pas par-dessus (31/10)");
                view.SelectForProbe(null);
                await Settle();
                Check(shell.GraphToolsInInspectorForProbe && shell.InspectorTitle == "Gros Graph", "…désélectionner rend les outils de la carte (" + shell.InspectorTitle + ")");
                view.SelectForProbe(keira.Id);
                await Settle();
                var all = view.ShownNodeCountForProbe;
                view.DepthForProbe(1);
                await Settle();
                var hop = view.ShownNodeCountForProbe;
                Check(hop >= 2 && hop < all, "le voisinage à un saut ne montre que le nœud et ses voisins (" + hop + " sur " + all + ")");
                view.DepthForProbe(0);
                await Settle();
                Check(view.ShownNodeCountForProbe == all, "« Tout » rend le graphe entier");

                var dirtyBefore = shell.DirtyForProbe;
                view.DragForProbe(keira.Id, 123, -45);
                await Settle();
                GraphPosition at;
                Check(project.GraphLayout.TryGetValue(keira.Id, out at) && at.Pinned && Math.Abs(at.X - 123) < 0.01 && shell.DirtyForProbe,
                    "un nœud tiré : sa position est épinglée dans le projet (.plot v43) et le projet est sale (avant : " + dirtyBefore + ")");
                var capture = Environment.GetEnvironmentVariable("MARABOOK_GRAPH_CAPTURE");
                Console.WriteLine("  [graphe] " + view.DebugForProbe);
                if (!string.IsNullOrEmpty(capture)) shell.CaptureForProbe(capture);

                view.ShowFacetForProbe("Présences");
                await Settle();
                var matrix = view.MatrixForProbe;
                Check(view.FacetForProbe == "Présences" && matrix.ColumnCountForProbe == graph.Writings.Count && matrix.RowCountForProbe >= 1,
                    "la matrice : une colonne par écrit du récit (" + matrix.ColumnCountForProbe + "), une ligne par fiche présente (" + matrix.RowCountForProbe + ")");
                Check(matrix.HasRowForProbe(keira.Id), "…Keira a sa ligne");
                // L'ordre des lignes (29/10) : apparition d'office, fréquence sur demande.
                var rowsByFirst = matrix.RowIdsForProbe();
                view.OrderByFrequency = true;
                await Settle();
                var rowsByFrequency = matrix.RowIdsForProbe();
                var columns = matrix.ColumnIdsForProbe();
                var nonIncreasing = rowsByFrequency.Count == rowsByFirst.Count;
                var previous = int.MaxValue;
                foreach (var rowId in rowsByFrequency)
                {
                    var total = 0;
                    foreach (var colId in columns) total += graph.PresenceCount(colId, rowId);
                    if (total > previous) nonIncreasing = false;
                    previous = total;
                }
                Check(view.OrderByFrequency && nonIncreasing, "Ordre › Fréquence : les fiches les plus présentes d'abord (" + rowsByFrequency.Count + " lignes)");
                view.OrderByFrequency = false;
                await Settle();
                Check(string.Join("|", matrix.RowIdsForProbe().ToArray()) == string.Join("|", rowsByFirst.ToArray()), "…Ordre d'apparition : l'ordre initial revient");
                Check(view.ScopeChoicesForProbe >= 3 && view.TypeLabelForProbe.StartsWith("Personnage"), "les filtres (28/10) : l'amplitude (" + view.ScopeChoicesForProbe + " choix) et la nature des fiches, Personnages d'office (" + view.TypeLabelForProbe + ")");
                var matrixCapture = Environment.GetEnvironmentVariable("MARABOOK_MATRIX_CAPTURE");
                if (!string.IsNullOrEmpty(matrixCapture)) shell.CaptureForProbe(matrixCapture);
                // L'amplitude en autocomplète strict (31/10, Rémi) : une frappe
                // sans réponse passe en rouge ; Entrée prend la première proposition.
                var scopeBox = view.ScopeBoxForProbe;
                Suggestions.AssumeFocusForProbe = true; // Focus() ne prend pas ici (fenêtre sans activation réelle)
                scopeBox.Text = "zzz-rien-de-tel";
                await Settle();
                Check(scopeBox.IsEditable && ReferenceEquals(scopeBox.Foreground, Chrome.Danger), "Amplitude : une frappe qui ne répond à aucun choix passe en rouge");
                var lastLabel = (scopeBox.Items[scopeBox.Items.Count - 1] as string ?? "").Trim();
                scopeBox.Text = lastLabel.Length > 6 ? lastLabel.Substring(2, 5) : lastLabel;
                await Settle();
                Check(!ReferenceEquals(scopeBox.Foreground, Chrome.Danger) && Suggestions.IsOpenFor(scopeBox), "…une frappe qui répond redevient noire et ouvre les propositions");
                scopeBox.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = scopeBox });
                await Settle();
                Check(scopeBox.SelectedIndex >= 0 && !Suggestions.IsOpenFor(scopeBox) && (scopeBox.Text ?? "").Trim() == (scopeBox.SelectedItem as string ?? "").Trim() && scopeBox.Text.Trim().Contains(lastLabel.Length > 6 ? lastLabel.Substring(2, 5) : lastLabel),
                    "…Entrée prend la première proposition et la sélectionne (« " + scopeBox.Text + " »)");
                Suggestions.AssumeFocusForProbe = false;
                view.ScopeForProbe(0);
                await Settle();
                var columnsBefore = matrix.ColumnCountForProbe;
                view.ScopeForProbe(view.ScopeChoicesForProbe - 1); // le dernier écrit du récit
                await Settle();
                Check(matrix.ColumnCountForProbe == 1 && matrix.ColumnCountForProbe < columnsBefore, "limiter l'amplitude à un écrit ne garde que sa colonne");
                // Les filtres survivent au recalcul (28/10) : le projet change,
                // on revient au graphe — même amplitude, même nature, même facette.
                view.TypeForProbe(0);
                await Settle();
                var scopeChosen = view.ScopeLabelForProbe;
                view.Stale = true;
                view.Open(project);
                await view.LoadingForProbe;
                await Settle();
                Check(view.FacetForProbe == "Présences" && view.ScopeLabelForProbe == scopeChosen && view.TypeLabelForProbe == "Toutes les fiches" && matrix.ColumnCountForProbe == 1,
                    "après un recalcul, les filtres de la matrice reviennent tels quels (« " + view.ScopeLabelForProbe + " », " + view.TypeLabelForProbe + ")");
                view.ScopeForProbe(0);
                view.TypeForProbe(0);
                await Settle();
                Check(matrix.ColumnCountForProbe == columnsBefore && matrix.RowCountForProbe >= 2, "tout le récit et toutes les fiches : la matrice entière revient");
                Check(!shell.GraphToolsInInspectorForProbe, "devant les Présences, le Général ne montre pas les outils de la Carte");
                view.ShowFacetForProbe("Carte");
                view.SelectForProbe(null); // Keira était encore choisie : sa fiche tenait le Général
                await Settle();
                Check(shell.GraphToolsInInspectorForProbe && view.FacetButtonCountForProbe == 2, "…de retour à la Carte, ils reviennent ; deux facettes seulement (l'Hygiène est retirée, 31/10)");
                var svg = view.Svg();
                Check(svg.StartsWith("<svg") && svg.Contains("<circle") && svg.Contains("Keira"), "l'export SVG dessine les nœuds et leurs titres");
                var png = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-graphe-" + Guid.NewGuid().ToString("N") + ".png");
                try
                {
                    view.ExportPng(png);
                    Check(System.IO.File.Exists(png) && new System.IO.FileInfo(png).Length > 1000, "l'export PNG écrit une image");
                }
                finally { try { System.IO.File.Delete(png); } catch (System.IO.IOException) { } }

                shell.Binder.SelectItem(keira.Id, true);
                await Settle();
                Check(!view.IsVisible && shell.CurrentForProbe == keira, "un clic dans la Pile reprend la main : le graphe se range, la fiche s'ouvre");
                shell.GoBackForProbe();
                await Settle();
                Check(view.IsVisible && shell.CurrentForProbe != null && shell.CurrentForProbe.Id == MainWindow.GraphItemId && !view.LoaderShownForProbe, "« Précédent » rouvre le graphe — sans recalcul, rien n'a changé");
                shell.Binder.SelectItem(keira.Id, true);
                await Settle();

                AppSettings.Profile = Profiles.Publisher;
                Profiles.Notify();
                await Settle();
                Check(!shell.Binder.GraphRowShownForProbe && !shell.GraphMenuShownForProbe, "profil Éditeur·ice : plus de ligne dans la Pile ni d'entrée de menu");
                shell.ShowGraphForProbe();
                await Settle();
                Check(!view.IsVisible, "…et la vue ne s'ouvre pas");
            }
            finally
            {
                AppSettings.Profile = before;
                Profiles.LoadHidden(hiddenBefore);
                Profiles.Notify();
                await Settle();
            }
        }

        /// <summary>Le premier item dont le titre commence ainsi, où qu'il soit dans la Pile ; null sinon.</summary>
        private static BinderItem FirstTitled(Project project, string prefix)
        {
            foreach (var root in project.Roots)
            {
                var found = FirstTitledUnder(root, prefix);
                if (found != null) return found;
            }
            return null;
        }

        private static BinderItem FirstTitledUnder(BinderItem item, string prefix)
        {
            if (item.Title != null && item.Title.StartsWith(prefix, StringComparison.Ordinal)) return item;
            foreach (var child in item.Children)
            {
                var found = FirstTitledUnder(child, prefix);
                if (found != null) return found;
            }
            return null;
        }

        private static BinderItem FirstOfKind(Project project, ItemKind kind)
        {
            foreach (var item in project.AllItems()) if (item.Kind == kind) return item;
            return null;
        }

        /// <summary>La passe des dialogues (29/10) : le grand bouton
        /// « Dialogues » du ruban Formatage, et la passe elle-même sur un
        /// écrit tout au cadratin (le cas moonlight) selon la norme des
        /// réglages — sans ouvrir la fenêtre comparative (modale).
        /// MARABOOK_RIBBON_CAPTURE=<png> enregistre la fenêtre, onglet
        /// Formatage ouvert.</summary>
        private static async Task ProbeDialogues(MainWindow shell)
        {
            var project = shell.Project;
            var text = FirstTitled(project, "Chapitre premier") ?? FirstOfKind(project, ItemKind.Text);
            if (text != null) shell.Binder.SelectItem(text.Id, true);
            await Settle();
            var editor = shell.Editor;
            Check(editor != null && editor.SelectRibbonTabForProbe("Formatage"), "le ruban de l'éditeur a un onglet Formatage");
            await Settle();
            Check(FindButton(shell, "Dialogues") != null, "…qui offre le grand bouton « Dialogues » (29/10)");
            Check(FindButton(shell, "Typographie") != null && FindButton(shell, "Options") != null, "…à côté de Typographie et Options");
            var capture = Environment.GetEnvironmentVariable("MARABOOK_RIBBON_CAPTURE"); // la fenêtre, onglet Formatage ouvert
            if (!string.IsNullOrEmpty(capture)) shell.CaptureForProbe(capture);
            editor.SelectRibbonTabForProbe("Texte");

            // Le cas moonlight : des répliques au cadratin, aucun guillemet, norme « guillemets ».
            var document = new TextDocument();
            foreach (var line in new[] { "Elle demanda :", "— Moi, c’est Alicia et toi ?", "— A…nna.", "Son prénom tomba." })
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = line });
                document.Paragraphs.Add(paragraph);
            }
            var options = new Marabook.Correction.TypographyOptions();
            var result = Marabook.Correction.DialoguePass.Run(document, options);
            Check(result.Blocks == 1 && result.Lines == 2 && result.Wrong == 1 && result.Changes.Count == 2,
                "la passe voit un dialogue de deux répliques hors norme, deux paragraphes à reprendre (" + result.Blocks + "/" + result.Lines + "/" + result.Changes.Count + ")");
            Check(PivotEdit.FlatText(result.Paragraphs[1]).StartsWith("« ") && PivotEdit.FlatText(result.Paragraphs[2]).EndsWith(" »"),
                "…guillemet ouvrant sur la première, fermant sur la dernière");
            options.DialogueOpen = "cadratin";
            result = Marabook.Correction.DialoguePass.Run(document, options);
            Check(result.Blocks == 1 && result.Changes.Count == 0, "norme cadratin : le même écrit est en règle");
            var compare = new TypographyCompareWindowProbe(shell, Marabook.Correction.DialoguePass.Run(document, new Marabook.Correction.TypographyOptions()));
            Check(compare.Title.StartsWith("Dialogues — "), "la fenêtre comparative porte le nom de la passe (" + compare.Title + ")");
            compare.Close();
        }

        /// <summary>Le lot de correctifs du 29/10 (Rémi) : ruban (Prépresse en
        /// dernier, approche et lignes lâches dans Formatage, Gabarit et
        /// marges grisés pour un écrit de livre, Veuves/Orphelines), croix de
        /// la barre Ctrl+F, vignettes de portée des styles, recherche de la
        /// Pile par nom, palette « Ouvrir par le nom », dialogue Nouveau
        /// livre, gabarits .marag.</summary>
        private static async Task ProbeFixes2910(MainWindow shell)
        {
            var project = shell.Project;
            var editor = shell.Editor;
            shell.HideVeilForProbe(); // la démo garde le voile de l'accueil : coquille désactivée, états « grisé » illisibles
            await Settle();
            // — Le ruban.
            var heads = editor.RibbonTabHeadersForProbe;
            Check(heads.EndsWith("|Prépresse") && !heads.Contains("Composition"), "le ruban : Composition est devenu Prépresse, en dernier (" + heads + ")");
            Check(editor.TrackingInFormatTabForProbe, "l'approche et les lignes lâches vivent dans Formatage");
            editor.SelectRibbonTabForProbe("Formatage");
            await Settle();
            Check(FindButton(shell, "Lignes lâches") != null, "…le bouton Lignes lâches s'y voit");
            var formatCapture = Environment.GetEnvironmentVariable("MARABOOK_FORMAT_CAPTURE");
            if (!string.IsNullOrEmpty(formatCapture)) shell.CaptureForProbe(formatCapture);
            // — Un écrit de livre : Gabarit, marges, taille et folio grisés ; hors livre, tout est actif.
            BinderItem inBook = null, outside = null;
            foreach (var item in project.AllItems())
            {
                if (item.Kind != ItemKind.Text || item.Document == null || item.RootCategory().CategoryKey != Project.KeyWritings) continue;
                if (inBook == null && !item.IsInsideOutOfBook() && item.EnclosingBook() != null) inBook = item;
                if (outside == null && item.EnclosingBook() == null) outside = item;
            }
            if (inBook != null)
            {
                shell.Binder.SelectItem(inBook.Id, true);
                await Settle();
                // 26/12 : l'onglet Gabarit a rejoint Prépresse — sa section seule est grisée, avec l'infobulle des marges.
                // (La vérification du libellé d'onglet « Gabarit » en gris clair est partie avec l'onglet.)
                Check(!editor.RibbonTabHeadersForProbe.Contains("Gabarit"), "l'onglet Gabarit n'existe plus (" + editor.RibbonTabHeadersForProbe + ")");
                editor.SelectRibbonTabForProbe("Prépresse");
                await Settle();
                var decorSection = editor.DecorSectionForProbe;
                Check(!editor.DecorSectionEnabledForProbe && !editor.PageGridEnabledForProbe && decorSection.Opacity < 1
                    && (ToolTip.GetTip(decorSection) as string) == "Réglés au niveau du livre (Gabarits & Format)",
                    "un écrit de livre (« " + inBook.Title + " ») : l'en-tête et le pied de page, les marges et la taille sont grisés, avec l'infobulle du livre");
                var headerBtn = FindButton(shell, "Éditer l'en-tête…");
                var previewBtn = FindButton(shell, "Aperçu des pages");
                var exportBtn = FindButton(shell, "Exporter l'écrit…");
                var printBtn = FindButton(shell, "Imprimer");
                Check(headerBtn != null && !headerBtn.IsEffectivelyEnabled && previewBtn != null && previewBtn.IsEffectivelyEnabled && exportBtn != null && exportBtn.IsEffectivelyEnabled && printBtn != null && printBtn.IsEffectivelyEnabled,
                    "…dans Prépresse, seule cette section est grisée : l'aperçu, l'impression et l'export restent actifs");
                var texte = shell.GetVisualDescendants().OfType<TabItem>().FirstOrDefault(t => (t.Header as string) == "Texte");
                var texteBg = texte == null ? null : texte.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "Bg");
                Check(texteBg != null && texte.IsEffectivelyEnabled && texteBg.Opacity >= 1 && !ReferenceEquals(Avalonia.Controls.Documents.TextElement.GetForeground(texteBg), Chrome.FaintText),
                    "…« Texte » garde son encre (actif : " + (texte == null ? "?" : texte.IsEffectivelyEnabled.ToString()) + ", opacité " + (texteBg == null ? "?" : texteBg.Opacity.ToString("0.00")) + ")");
                editor.SelectRibbonTabForProbe("Formatage"); // l'onglet où la sonde était, et où vit « Typographie »
                await Settle();
                var typographyBtn = FindButton(shell, "Typographie");
                Check(typographyBtn != null && typographyBtn.IsEffectivelyEnabled, "…les boutons du ruban restent actifs (Typographie : " + (typographyBtn == null ? "absent" : typographyBtn.IsEffectivelyEnabled.ToString()) + ")");
            }
            else Console.WriteLine("  (aucun écrit de livre dans la démo : grisage non vérifié)");
            if (outside != null)
            {
                shell.Binder.SelectItem(outside.Id, true);
                await Settle();
                Check(editor.DecorSectionEnabledForProbe && editor.PageGridEnabledForProbe && editor.DecorSectionForProbe.Opacity >= 1 && ToolTip.GetTip(editor.DecorSectionForProbe) == null,
                    "un écrit hors livre (« " + outside.Title + " ») : l'en-tête et le pied de page, les marges et la taille restent actifs");
            }
            else Console.WriteLine("  (aucun écrit hors livre dans la démo : l'inverse n'est pas vérifié)");
            // — Veuves/Orphelines.
            editor.SelectRibbonTabForProbe("Mise en page");
            await Settle();
            Check(editor.WidowMarksButtonVisibleForProbe && editor.WidowMarksShownForProbe, "Mise en page › Veuves/Orphelines : visible et actif d'office");
            editor.ToggleWidowMarksForProbe();
            Check(!ComposedRenderer.ShowWidowMarks && !AppSettings.ShowWidowMarks, "…décoché : les marqueurs se taisent (la composition ne bouge pas)");
            editor.ToggleWidowMarksForProbe();
            Check(ComposedRenderer.ShowWidowMarks && AppSettings.ShowWidowMarks, "…recoché : ils reviennent");
            editor.SelectRibbonTabForProbe("Texte");
            await Settle();
            // — Les vignettes de portée des styles, dans le combo du ruban.
            Check(editor.StyleComboEntriesForProbe > 0 && editor.StyleComboScopeIconsForProbe == editor.StyleComboEntriesForProbe,
                "chaque style du ruban porte sa vignette de portée (" + editor.StyleComboScopeIconsForProbe + "/" + editor.StyleComboEntriesForProbe + ")");
            var stylesCapture = Environment.GetEnvironmentVariable("MARABOOK_STYLES_CAPTURE"); // les lignes de la liste des styles, rendues à part
            if (!string.IsNullOrEmpty(stylesCapture))
            {
                var rows = new StackPanel { Margin = new Thickness(8) };
                var sheet = project.Styles;
                var bookStyle = new ParagraphStyle { Id = "sonde-livre", Name = "Style du livre (sonde)", Scope = ParagraphStyle.ScopeBook };
                var docStyle = new ParagraphStyle { Id = "sonde-ecrit", Name = "Style de l'écrit (sonde)", Scope = ParagraphStyle.ScopeDocument };
                foreach (var style in sheet.Styles) rows.Children.Add(StylesPanel.RowContent(style));
                rows.Children.Add(StylesPanel.RowContent(bookStyle));
                rows.Children.Add(StylesPanel.RowContent(docStyle));
                var frame = new Border { Background = Chrome.RaisedBg, Child = rows, Width = 260 };
                frame.Measure(new Size(260, 400));
                frame.Arrange(new Rect(0, 0, 260, frame.DesiredSize.Height));
                using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(260, Math.Max(1, (int)frame.DesiredSize.Height)), new Vector(96, 96)))
                {
                    bitmap.Render(frame);
                    bitmap.Save(stylesCapture);
                }
            }
            // — La croix de la barre Ctrl+F.
            editor.ShowSearch();
            await Settle();
            var close = shell.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => (ToolTip.GetTip(b) as string ?? "") == "Fermer (Échap)");
            Check(editor.SearchBarShownForProbe && close != null, "la barre Ctrl+F a sa croix de fermeture");
            if (close != null) close.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Settle();
            Check(!editor.SearchBarShownForProbe, "…qui la referme");
            // — La recherche de la Pile par nom.
            var sample = FirstTitled(project, "Chapitre") ?? FirstOfKind(project, ItemKind.Text);
            if (sample != null)
            {
                var byName = BinderView.NameMatches(project, sample.Title, SearchKind.All, 50);
                Check(byName.Count >= 1 && byName.Contains(sample), "la recherche de la Pile trouve « " + sample.Title + " » par son nom (" + byName.Count + ")");
                var bodyWord = "xyzzyquux"; // un mot qui n'est dans aucun titre
                Check(BinderView.NameMatches(project, bodyWord, SearchKind.All, 50).Count == 0, "…et ne cherche que les noms (un mot absent des titres ne rend rien)");
            }
            // — La palette « Ouvrir par le nom » (Ctrl+,).
            var palette = shell.QuickOpenForProbe;
            await Settle();
            Check(palette != null && palette.IsOpen && palette.BackdropShownForProbe, "Ctrl+, ouvre la palette « Ouvrir par le nom » au milieu de la fenêtre, sur un voile qui couvre le reste");
            if (sample != null && palette != null)
            {
                palette.TypeForProbe(sample.Title.Substring(0, Math.Min(5, sample.Title.Length)));
                await Settle();
                var paletteCapture = Environment.GetEnvironmentVariable("MARABOOK_PALETTE_CAPTURE");
                if (!string.IsNullOrEmpty(paletteCapture)) shell.CaptureForProbe(paletteCapture);
                var firstId = palette.FirstResultIdForProbe;
                Check(palette.ResultCountForProbe >= 1 && firstId != null, "…taper un début de nom liste les éléments (" + palette.ResultCountForProbe + ")");
                palette.ChooseForProbe();
                await Settle();
                Check(!palette.IsOpen && shell.Binder.SelectedItem != null && shell.Binder.SelectedItem.Id == firstId, "…choisir un résultat le sélectionne dans la Pile et referme la palette");
            }
            else if (palette != null) palette.Close();
            // — Les pages et les outils de l'Atelier répondent à leur nom ; le projet actif passe devant (24/12).
            if (palette != null)
            {
                var writingsRoot = project.Category(Project.KeyWritings);
                var scopeFolder = new BinderItem { Kind = ItemKind.Folder, Title = "Dossier actif (sonde)", Parent = writingsRoot };
                var strayText = new BinderItem { Kind = ItemKind.Text, Title = "Conjugueur du marabout", Document = TextDocument.FromPlainText("Dehors."), Parent = writingsRoot };
                var scopedText = new BinderItem { Kind = ItemKind.Text, Title = "Conjugueur du marabout", Document = TextDocument.FromPlainText("Dedans."), Parent = scopeFolder };
                scopeFolder.Children.Add(scopedText);
                writingsRoot.Children.Insert(0, strayText); // AVANT le dossier actif dans la Pile : la priorité ne doit rien à l'ordre
                writingsRoot.Children.Add(scopeFolder);
                var scopeBefore = project.ActiveScopeId;
                project.ActiveScopeId = scopeFolder.Id;
                shell.Binder.Rebuild();
                try
                {
                    palette = shell.QuickOpenForProbe;
                    await Settle();
                    palette.TypeForProbe("conjugueur"); // 24/12 : Chop-Chop est parti dans le DLC Toolbox — le Conjugueur, lui, est toujours de Marabook
                    await Settle();
                    var ids = palette.ResultIdsForProbe;
                    Check(ids.Count >= 3 && ids[0] == scopedText.Id && ids[1] == strayText.Id, "Ctrl+, : l'écrit du projet actif passe devant son homonyme, même rangé après lui dans la Pile");
                    Check(ids.Count >= 2 && palette.ActiveMarkedForProbe(0) && !palette.ActiveMarkedForProbe(1), "…et lui seul porte la pastille « Projet actif »");
                    var toolRow = ids.FindIndex(delegate(string id) { return id != null && project.FindById(id) == null; });
                    Check(toolRow >= 2, "…l'outil Conjugueur de l'Atelier répond à son nom, après les écrits du projet (ligne " + (toolRow + 1) + ")");
                    if (toolRow >= 0) palette.ChooseForProbe(toolRow);
                    for (var i = 0; i < 2; i++) await Settle();
                    Check(!palette.IsOpen && shell.AtelierForProbe != null && shell.AtelierForProbe.IsVisible && shell.AtelierForProbe.ToolForProbe == AtelierView.ToolConjugator,
                        "…le choisir ouvre l'Atelier sur cet outil (" + (shell.AtelierForProbe == null ? "-" : shell.AtelierForProbe.ToolForProbe) + ")");
                    foreach (var name in new[] { "Atelier", "Relectures", "Centre d'aide", "Journal perso", "Gros Graph", "Profiler" })
                    {
                        palette = shell.QuickOpenForProbe;
                        await Settle();
                        palette.TypeForProbe(name);
                        await Settle();
                        var rows = palette.ResultIdsForProbe;
                        Check(rows.Exists(delegate(string id) { return id != null && project.FindById(id) == null; }), "Ctrl+, : la page « " + name + " » répond à son nom");
                        palette.Close();
                    }
                }
                finally
                {
                    if (palette.IsOpen) palette.Close();
                    project.ActiveScopeId = scopeBefore;
                    writingsRoot.Children.Remove(strayText);
                    writingsRoot.Children.Remove(scopeFolder);
                    shell.Binder.Rebuild();
                    if (sample != null) shell.Binder.SelectItem(sample.Id);
                    await Settle();
                }
            }
            var commaShown = AppSettings.MacKeys ? "⌘," : "Ctrl+,"; // macOS écrit ⌘ (1/11 : la sonde des runners Mac)
            Check(AppSettings.DisplayGesture("Ctrl+OemComma") == commaShown, "le raccourci s'affiche « " + commaShown + " » (" + AppSettings.DisplayGesture("Ctrl+OemComma") + ")");
            // — Le dialogue Nouveau livre (bâti sans être montré).
            var withFormat = NewBookDialog.BuildForProbe(true);
            var template = withFormat.TemplateForProbe;
            Check(withFormat.HasFormatForProbe && (withFormat.FormatForProbe ?? "").StartsWith("A5") && withFormat.MirrorForProbe,
                "Nouveau livre : format A5 et marges miroir d'office (" + withFormat.FormatForProbe + ")");
            Check(Math.Abs(template.PageWidthMm - 148) < 0.1 && Math.Abs(template.MarginLeftMm - 30) < 0.1 && Math.Abs(template.MarginRightMm - 20) < 0.1,
                "…le gabarit qui en sort : 148 mm de large, petit fond 30, grand fond 20");
            var writer = NewBookDialog.BuildForProbe(false);
            var plain = writer.TemplateForProbe;
            Check(!writer.HasFormatForProbe && Math.Abs(plain.PageWidthMm - 210) < 0.1 && Math.Abs(plain.MarginLeftMm - 25) < 0.1 && Math.Abs(plain.MarginRightMm - 25) < 0.1,
                "…sans « Gabarits et format » au profil : le titre seul, A4, marges uniformes de 25 mm");
            withFormat.Close();
            writer.Close();
            // — Les gabarits .marag (l'ancien .usgab encore lu).
            var gabarit = FirstOfKind(project, ItemKind.PageTemplate);
            if (gabarit != null)
            {
                var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-sonde-marag");
                System.IO.Directory.CreateDirectory(folder);
                var path = System.IO.Path.Combine(folder, "sonde" + Marabook.Persistence.GabaritFile.Extension);
                Marabook.Persistence.GabaritFile.Export(gabarit, path);
                var back = Marabook.Persistence.GabaritFile.Import(path);
                Check(path.EndsWith(".marag") && back != null && back.Title == gabarit.Title, "un gabarit s'exporte en .marag et se relit (« " + back.Title + " »)");
                var legacy = System.IO.Path.Combine(folder, "ancien.usgab");
                System.IO.File.WriteAllText(legacy, System.IO.File.ReadAllText(path).Replace("\"marag\"", "\"usgab\""), new System.Text.UTF8Encoding(false));
                var old = Marabook.Persistence.GabaritFile.Import(legacy);
                Check(old != null && old.Title == gabarit.Title, "…et un .usgab d'avant se lit encore");
                Check(Marabook.Persistence.GabaritFile.Filter.Contains("*.marag;*.usgab"), "le filtre de fichiers propose les deux extensions");
            }
            else Console.WriteLine("  (aucun gabarit dans la démo : export .marag non vérifié)");
        }

        /// <summary>2.0.0 (21/12, Rémi) — L'AIDE, qui remplace la visite guidée : le tutoriel général
        /// demande un niveau (trois tuiles, jamais « Moi-même »), montre les étapes de ce niveau en
        /// fenêtres illustrées, finit par les raccourcis et débloque « Tour du proprio » quand on va
        /// au bout (pas quand on ferme) ; F1 ouvre l'aide de la page courante ; le Centre d'aide liste
        /// les aides du niveau, cherche, et porte la FAQ. Sonde ciblée : MARABOOK_PROBE_ONLY=aide.</summary>
        private static async Task ProbeTutorial(MainWindow shell)
        {
            Console.WriteLine("— L'aide : tutoriel général, F1, Centre d'aide (21/12)");
            Check(MainWindow.TutorialAsset("Tutoriel.md") != null && MainWindow.TutorialAsset("Aide.md") != null && MainWindow.TutorialAsset("FAQ.md") != null, "les trois fichiers de l'aide sont embarqués");
            var book = MainWindow.HelpBookNow();
            var profileBefore = AppSettings.Profile;
            AppSettings.Achievements.Remove(Achievements.Tutorial);
            var achievementsBefore = AppSettings.Achievements.Count;

            // — Le tutoriel général : le choix du niveau d'abord.
            Check(shell.StartTutorial() && shell.HelpWindowForProbe != null, "« Tutoriel général » ouvre une fenêtre d'aide (plus de projet d'exemple)");
            await Settle();
            var window = shell.HelpWindowForProbe;
            Check(window.AskingForProbe && window.LevelTilesForProbe == 3, "elle demande d'abord le niveau : trois tuiles, sans « Moi-même » (" + window.LevelTilesForProbe + ")");
            Shot(window, "aide-choix-du-niveau");
            window.ChooseLevelForProbe(1);
            await Settle();
            var writer = book.Tutorial(1);
            Check(!window.AskingForProbe && window.StepCountForProbe == writer.Count && writer.Count < book.Tutorial(3).Count, "niveau Écrivain : " + window.StepCountForProbe + " étapes, moins que le Cinglé (" + book.Tutorial(3).Count + ")");
            Check(window.StepTitleForProbe == "Bienvenue dans Marabook" && !window.PreviousEnabledForProbe, "première étape : « Bienvenue dans Marabook », Précédent grisé");
            Check(window.PictureShownForProbe, "…avec son image");
            window.NextForProbe();
            await Settle();
            Check(window.BackdropForProbe && ModalChrome.Applies(window), "la fenêtre d'où elle vient est voilée et floutée tant que l'aide est ouverte");
            Check(window.StepTitleForProbe == "Comment ça fonctionne" && window.FrameCountForProbe >= 2, "deuxième étape : « Comment ça fonctionne », en animation (" + window.FrameCountForProbe + " vues)");
            Shot(window, "aide-tutoriel-etape");
            window.PreviousForProbe();
            await Settle();
            Check(window.IndexForProbe == 0, "Précédent revient à la première étape");
            var withoutPicture = 0;
            for (var i = 0; i < writer.Count - 1; i++)
            {
                window.NextForProbe();
                await Settle();
                if (writer[window.IndexForProbe].Images.Count > 0 && !window.PictureShownForProbe) withoutPicture++;
            }
            Check(withoutPicture == 0, "chaque étape illustrée montre son image (" + withoutPicture + " sans)");
            Check(window.IndexForProbe == writer.Count - 1 && (window.NextLabelForProbe ?? "").StartsWith("Terminer"), "le parcours mène à la dernière étape, « Terminer »");
            Check(writer[writer.Count - 1].Items.Count >= 9, "…qui liste les raccourcis (" + writer[writer.Count - 1].Items.Count + ")");
            Shot(window, "aide-tutoriel-raccourcis");
            Check(AppSettings.Achievements.Count == achievementsBefore, "aucun succès débloqué en route");
            window.NextForProbe(); // Terminer
            await Settle();
            Check(shell.HelpWindowForProbe == null && (shell.Content as Visual).Effect == null, "Terminer : la fenêtre se ferme, le flou se lève");
            Check(AppSettings.Achievements.ContainsKey(Achievements.Tutorial), "…et « Tour du proprio » est débloqué");
            // Fermer sans terminer : pas de succès.
            AppSettings.Achievements.Remove(Achievements.Tutorial);
            shell.StartTutorial();
            await Settle();
            shell.HelpWindowForProbe.ChooseLevelForProbe(3);
            await Settle();
            Check(shell.HelpWindowForProbe.StepCountForProbe == book.Tutorial(3).Count, "niveau Cinglé : " + shell.HelpWindowForProbe.StepCountForProbe + " étapes");
            shell.HelpWindowForProbe.Close();
            await Settle();
            Check(shell.HelpWindowForProbe == null && !AppSettings.Achievements.ContainsKey(Achievements.Tutorial), "Fermer avant la fin : pas de succès");

            // — F1 : l'aide de la page où l'on se trouve.
            BinderItem text = null, sheet = null;
            foreach (var item in shell.Project.AllItems())
            {
                if (item.RootCategory() == null || item.RootCategory().CategoryKey == Project.KeyTrash) continue;
                if (text == null && item.Kind == ItemKind.Text && item.RootCategory().CategoryKey == Project.KeyWritings) text = item;
                if (sheet == null && item.Kind == ItemKind.Sheet) sheet = item;
            }
            if (text != null)
            {
                shell.Binder.SelectItem(text.Id, true);
                await Settle();
                Check(shell.HelpPage() == "editeur", "un écrit ouvert : la page « editeur » (" + shell.HelpPage() + ")");
                shell.OpenPageHelp();
                await Settle();
                var help = shell.HelpWindowForProbe;
                Check(help != null && help.HeadingForProbe == book.ForPage("editeur").Title && !help.AskingForProbe, "F1 y ouvre « " + book.ForPage("editeur").Title + " », sans demander de niveau");
                if (help != null) Shot(help, "aide-f1-editeur");
                shell.OpenPageHelp();
                await Settle();
                Check(shell.HelpWindowForProbe == null, "F1 de nouveau la referme");
            }
            if (sheet != null)
            {
                shell.Binder.SelectItem(sheet.Id, true);
                await Settle();
                Check(shell.HelpPage() == "fiche", "une fiche ouverte : la page « fiche » (" + shell.HelpPage() + ")");
            }
            shell.ShowAtelier();
            await Settle();
            Check(shell.HelpPage() == "atelier", "l'Atelier : la page « atelier »");
            shell.Binder.SelectItem(shell.Project.Category(Project.KeyWritings).Id, true);
            await Settle();
            Check(shell.HelpPage() == "ecrits", "le tableau des écrits : la page « ecrits » (" + shell.HelpPage() + ")");
            Check(AppSettings.Gesture("help") == "F1", "le raccourci d'origine de l'aide est F1 (" + AppSettings.Gesture("help") + ")");

            // — Le Centre d'aide : une page de la section Outils.
            shell.ShowHelpCenter();
            await Settle();
            var center = shell.HelpCenterForProbe;
            Check(center != null && center.IsVisible && shell.HelpPage() == "centre-aide", "le Centre d'aide s'ouvre depuis la Pile, section Outils");
            Check(center.TileCountForProbe == book.TopicsFor(3).Count && center.TileCountForProbe >= 15, "sans profil, toutes les aides : " + center.TileCountForProbe + " tuiles");
            var questions = 0;
            // sans profil, le Centre montre ce que voit le niveau 3 : une question réservée aux Écrivain·es
            // (« Pourquoi l'Univers est-il verrouillé ? », 26/12) n'y est pas
            var writerOnly = 0;
            foreach (var section in book.Faq) foreach (var question in section.Steps) { if (question.For(3)) questions++; else writerOnly++; }
            Check(center.QuestionCountForProbe == questions && questions >= 12, "la FAQ : " + center.QuestionCountForProbe + " questions (et " + writerOnly + " réservée(s) à un autre niveau)");
            Shot(center, "aide-centre");
            AppSettings.Profile = Profiles.Publisher;
            center.Load(book);
            Check(center.TileCountForProbe == book.TopicsFor(2).Count && center.TileCountForProbe < book.TopicsFor(3).Count, "niveau Éditeur : " + center.TileCountForProbe + " tuiles seulement");
            center.EverythingForProbe(true);
            Check(center.TileCountForProbe == book.TopicsFor(3).Count, "« Montrer les aides de tous les niveaux » les rend toutes");
            center.EverythingForProbe(false);
            AppSettings.Profile = profileBefore;
            center.Load(book);
            center.SearchForProbe("parallélisme");
            Check(center.TileCountForProbe >= 1 && center.TileCountForProbe < book.TopicsFor(3).Count, "la recherche « parallélisme » ne garde que ce qui en parle (" + center.TileCountForProbe + ")");
            center.SearchForProbe("xyzzy introuvable");
            Check(center.TileCountForProbe == 0 && center.QuestionCountForProbe == 0 && center.EmptyShownForProbe, "une recherche sans résultat le dit");
            center.SearchForProbe("");
            center.OpenTopicForProbe("frises");
            await Settle();
            Check(shell.HelpWindowForProbe != null && shell.HelpWindowForProbe.HeadingForProbe == "Les frises" && shell.HelpWindowForProbe.StepCountForProbe == book.Topic("frises").Steps.Count,
                "une tuile ouvre sa fenêtre d'aide, toutes étapes comprises");
            if (shell.HelpWindowForProbe != null) { Shot(shell.HelpWindowForProbe, "aide-frises"); shell.HelpWindowForProbe.Close(); }
            await Settle();

            // — L'aide des fenêtres de paramétrage (23/12, Rémi) : le « ? » de la barre de titre et F1, par-dessus la fenêtre.
            var orphans = new List<string>();
            foreach (var page in DialogHelp.Pages) if (book.ForPage(page) == null) orphans.Add(page);
            Check(orphans.Count == 0, orphans.Count == 0 ? "chaque fenêtre de paramétrage a son sujet d'aide (" + DialogHelp.Pages.Length + ")" : "fenêtres sans aide : " + string.Join(", ", orphans.ToArray()));
            Func<Window, Button> helpButton = delegate(Window host)
            {
                foreach (var visual in host.GetVisualDescendants())
                {
                    var button = visual as Button;
                    if (button != null && (button.Tag as string) == "modal-help") return button;
                }
                return null;
            };
            var templates = TemplatesDialog.OpenForTutorial(shell, shell.Project.Templates, shell.Project);
            await Settle();
            Check(DialogHelp.PageOf(templates) == "fenetre-modeles" && helpButton(templates) != null, "l'éditeur de modèles porte un « ? » dans sa barre de titre");
            Check(DialogHelp.Toggle(templates) && DialogHelp.OpenForProbe != null, "le « ? » ouvre une fenêtre d'aide");
            await Settle();
            var over = DialogHelp.OpenForProbe;
            Check(over != null && over.HeadingForProbe == book.ForPage("fenetre-modeles").Title && ReferenceEquals(over.Owner, templates) && templates.IsVisible,
                "…« " + book.ForPage("fenetre-modeles").Title + " », posée par-dessus l'éditeur, qui reste ouvert");
            Check(over != null && over.StepCountForProbe >= 4 && over.PictureShownForProbe, "…avec ses étapes illustrées (" + (over == null ? 0 : over.StepCountForProbe) + ")");
            if (over != null) Shot(over, "aide-fenetre-modeles");
            Check(shell.HelpWindowForProbe == null, "…sans toucher à l'aide de la page");
            DialogHelp.Toggle(templates);
            await Settle();
            Check(DialogHelp.OpenForProbe == null && templates.IsVisible, "F1 de nouveau la referme, l'éditeur est toujours là");
            DialogHelp.Toggle(templates);
            await Settle();
            templates.Close();
            await Settle();
            Check(DialogHelp.OpenForProbe == null, "fermer la fenêtre de paramétrage emporte son aide");
            var plain = new InputDialogProbeWindow();
            Check(DialogHelp.PageOf(plain) == null && !DialogHelp.Toggle(plain), "une fenêtre sans aide à elle n'a ni « ? » ni F1");

            // — Un .gif posé à la main se lit vue par vue.
            var gif = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-sonde-aide.gif");
            try
            {
                System.IO.File.WriteAllBytes(gif, Convert.FromBase64String("R0lGODlhBAAEAPEAAAAAAP8AAAD/AAAA/yH/C05FVFNDQVBFMi4wAwEAAAAh+QQEMgAAACwAAAAABAAEAAACCkyYMGHChAkTJgUAIfkEBB4AAAAsAAAAAAQABAAAAgqUKFGiRIkSJUoFADs="));
                using (var media = HelpMedia.Load(new[] { gif }))
                    Check(media != null && media.Frames.Count == 2 && media.Durations[0] == 500 && media.Durations[1] == 300, "un .gif de deux vues : " + (media == null ? "illisible" : media.Frames.Count + " vues, " + media.Durations[0] + " puis " + media.Durations[1] + " ms"));
            }
            finally { try { System.IO.File.Delete(gif); } catch (Exception) { } }
            shell.Binder.SelectItem(shell.Project.Category(Project.KeyWritings).Id, true);
            await Settle();
        }

        /// <summary>Une fenêtre quelconque, sans aide à elle.</summary>
        private sealed class InputDialogProbeWindow : Window { }

        /// <summary>La fenêtre comparative bâtie sans être montrée (son titre).</summary>
        private sealed class TypographyCompareWindowProbe
        {
            public readonly string Title;
            private readonly Window _window;
            public TypographyCompareWindowProbe(MainWindow shell, Marabook.Correction.TypographyPassResult result)
            {
                _window = TypographyCompareWindow.BuildForProbe(shell, result, "Sonde", "Dialogues");
                Title = _window.Title;
            }
            public void Close() { _window.Close(); }
        }
    }
}
