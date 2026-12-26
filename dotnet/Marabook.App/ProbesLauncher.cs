using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>SONDE DE LA FENÊTRE DE LANCEMENT (04/12/2026, Rémi) : quels lancements la montrent, le code
    /// « dev-launcher » de la palette Ctrl+, qui la remontre, sa silhouette (l'image à 60 %, sans barre de
    /// titre ni habit de dialogue), l'anneau dans le coin bas droit de l'image.
    /// MARABOOK_PROBE_ONLY=lanceur la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeLauncher(MainWindow shell)
        {
            Console.WriteLine("-- la fenêtre de lancement : l'image, l'anneau, « dev-launcher » (2.0.0)");
            LaunchSplash splash = null;
            try
            {
                shell.HideVeilForProbe();
                Check(LaunchSplash.Wanted(new Launch()) && LaunchSplash.Wanted(new Launch { Demo = true }), "un lancement ordinaire (ou « --demo ») montre la fenêtre de lancement");
                Check(!LaunchSplash.Wanted(new Launch { Probe = true }) && !LaunchSplash.Wanted(new Launch { CapturePath = "x.png" }) && !LaunchSplash.Wanted(new Launch { UpdateProbe = true })
                    && !LaunchSplash.Wanted(new Launch { BetaPath = "x.beta" }), "…jamais une sonde, une capture, un diagnostic ni un fichier de relecture");

                var palette = shell.QuickOpenForProbe;
                await Settle();
                palette.TypeForProbe("dev-launche");
                await Settle();
                Check(palette.FirstResultIdForProbe == null || !palette.FirstResultIdForProbe.Contains("dev-launcher"), "« dev-launche » : pas encore le code");
                palette.TypeForProbe(Skins.DevLauncher);
                await Settle();
                Check(palette.ResultCountForProbe == 1 && palette.FirstResultIdForProbe != null && palette.FirstResultIdForProbe.Contains("dev-launcher"), "« dev-launcher » dans la palette : une ligne de mise au point");
                palette.ChooseForProbe();
                for (var i = 0; i < 3; i++) await Settle();
                splash = shell.OwnedWindows.OfType<LaunchSplash>().FirstOrDefault();
                Check(splash != null && !palette.IsOpen, "valider : la fenêtre de lancement paraît, la palette se referme");
                if (splash == null) return;
                Check(splash.SystemDecorations == SystemDecorations.None && !ModalChrome.DressedForProbe(splash) && !splash.CanResize
                    && splash.WindowStartupLocation == WindowStartupLocation.CenterScreen, "…sans barre de titre ni habit de dialogue, au milieu de l'écran");
                Check(Math.Abs(splash.Bounds.Width - LaunchSplash.ShownWidth) < 1 && Math.Abs(splash.Bounds.Height - LaunchSplash.ShownHeight) < 1,
                    "…petite : " + LaunchSplash.ShownWidth + " × " + LaunchSplash.ShownHeight + " (" + splash.Bounds.Width + " × " + splash.Bounds.Height + ")");
                var clear = splash.Background as Avalonia.Media.ISolidColorBrush;
                Check(clear != null && clear.Color.A == 0 && splash.TransparencyLevelHint.Contains(WindowTransparencyLevel.Transparent)
                    && !((Control)splash.Content).GetVisualDescendants().OfType<Border>().Any(delegate(Border border) { return border.BorderThickness.Left > 0 || border.Background != null; }),
                    "…fenêtre transparente, sans fond ni cadre : les coins arrondis de l'image laissent voir le bureau");
                var picture = splash.GetVisualDescendants().OfType<Image>().FirstOrDefault(delegate(Image image) { return "launch-picture".Equals(image.Tag); });
                var bitmap = picture == null ? null : picture.Source as Avalonia.Media.Imaging.Bitmap;
                Check(bitmap != null && bitmap.PixelSize.Width == 885 && bitmap.PixelSize.Height == 700 && Math.Abs(picture.Bounds.Width - LaunchSplash.ShownWidth) < 1 && Math.Abs(picture.Bounds.Height - LaunchSplash.ShownHeight) < 1,
                    "…l'image embarquée (885 × 700) la remplit, sans déformation");
                var ring = splash.GetVisualDescendants().OfType<Control>().FirstOrDefault(delegate(Control control) { return "launch-ring".Equals(control.Tag); });
                var corner = ring == null ? null : ring.TranslatePoint(new Point(ring.Bounds.Width, ring.Bounds.Height), splash);
                Check(corner.HasValue && ring.Bounds.Width > 16 && ring.Bounds.Width < 40
                    && LaunchSplash.ShownWidth - corner.Value.X > 8 && LaunchSplash.ShownWidth - corner.Value.X < 40
                    && LaunchSplash.ShownHeight - corner.Value.Y > 8 && LaunchSplash.ShownHeight - corner.Value.Y < 40,
                    "…l'anneau dans son coin bas droit (" + (corner.HasValue ? (int)(LaunchSplash.ShownWidth - corner.Value.X) + " px du bord droit, " + (int)(LaunchSplash.ShownHeight - corner.Value.Y) + " px du bas" : "absent") + ")");
                Check(splash.SpinsOnRenderThread, "…et sa rotation confiée au compositeur : il tourne aussi quand le fil d'interface travaille");
                Shot(splash, "lanceur.png");
                splash.Close();
                await Settle();
                Check(!shell.OwnedWindows.OfType<LaunchSplash>().Any(), "refermée, il n'en reste rien");
                splash = null;

                // Sous un skin (04/12, Rémi sous « Gardien du Feu » : des coins noirs) : un skin pose son fond sur
                // toute fenêtre qui s'ouvre — pas sur celle-ci, qui doit rester transparente.
                var skinBefore = Marabook.Settings.AppSettings.Skin;
                try
                {
                    Marabook.Settings.AppSettings.Skin = Skins.MuseumFire;
                    shell.ApplyAppearanceForProbe();
                    await Settle();
                    splash = LaunchSplash.Preview(shell);
                    for (var i = 0; i < 3; i++) await Settle();
                    var under = splash.Background as Avalonia.Media.ISolidColorBrush;
                    Check(!Skin.Plain && under != null && under.Color.A == 0, "sous « Gardien du Feu » aussi, la fenêtre reste transparente (le skin n'y pose pas son fond)");
                    Shot(splash, "lanceur-feu.png");
                    splash.Close();
                    splash = null;
                }
                finally
                {
                    Marabook.Settings.AppSettings.Skin = skinBefore;
                    shell.ApplyAppearanceForProbe();
                    await Settle();
                }
            }
            catch (Exception error)
            {
                Check(false, "la sonde de la fenêtre de lancement est allée au bout (" + error.GetType().Name + " : " + error.Message + ")");
            }
            finally
            {
                if (splash != null) splash.Close();
            }
        }
    }
}
