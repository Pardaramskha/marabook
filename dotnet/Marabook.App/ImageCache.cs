using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>Les images du projet décodées UNE fois (porté de
    /// View/ImageCache.cs) : la table est faible sur l'objet ProjectImage —
    /// une image remplacée ou purgée libère sa bitmap avec elle. Une image
    /// plus large que MaxDecodeWidth est décodée à cette largeur ; une image
    /// illisible est mémorisée comme telle.</summary>
    public static class ImageCache
    {
        public const int MaxDecodeWidth = 1600;

        private static readonly ConditionalWeakTable<ProjectImage, object> Cache = new ConditionalWeakTable<ProjectImage, object>();
        private static readonly object Unreadable = new object();

        public static Bitmap For(ProjectImage stored)
        {
            if (stored == null || stored.Bytes == null) return null;
            object cached;
            if (Cache.TryGetValue(stored, out cached)) return cached as Bitmap;
            var bitmap = DecodeForScreen(stored);
            try { Cache.Add(stored, (object)bitmap ?? Unreadable); }
            catch (ArgumentException) { }
            EnsurePreview(stored, bitmap);
            return bitmap;
        }

        private static Bitmap DecodeForScreen(ProjectImage stored)
        {
            var width = ImageHeader.PixelWidth(stored.Bytes);
            return TryDecode(stored.Bytes, width > MaxDecodeWidth ? MaxDecodeWidth : 0);
        }

        // ============================================================ chargement différé (05/12/2026)
        //
        // Voulu par Rémi : une image lourde ne doit pas retenir l'ouverture d'un
        // écrit. Depuis le lot A, les images des écrits sont gardées en pleine
        // définition : en décoder vingt de 24 millions de pixels sur le fil de
        // l'interface gelait la page plusieurs secondes. Désormais la page se
        // dessine tout de suite avec l'APERÇU basse qualité de chaque image
        // (quelques dizaines de pixels, gardé dans le .plot), pendant que la
        // vraie se décode en arrière-plan — puis la page se redessine.

        /// <summary>Le plus grand côté de l'aperçu, en pixels.</summary>
        public const int PreviewSide = 64;

        /// <summary>Tout décoder sur-le-champ, comme avant : les sondes et les captures, qui photographient la page.</summary>
        public static bool Synchronous;

        /// <summary>Une image attendue vient d'arriver (fil de l'interface) : les pages se redessinent.</summary>
        public static event Action Ready;

        private static readonly ConditionalWeakTable<ProjectImage, object> Placeholders = new ConditionalWeakTable<ProjectImage, object>();
        private static readonly HashSet<ProjectImage> Waiting = new HashSet<ProjectImage>();
        private static readonly List<ProjectImage> Queue = new List<ProjectImage>(); // la dernière demandée d'abord : c'est celle qu'on regarde
        private static int _workers;
        private const int MaxWorkers = 2;

        /// <summary>Pour la sonde : les images en cours de décodage.</summary>
        public static int PendingCount { get { lock (Waiting) return Waiting.Count; } }

        /// <summary>L'image pour l'écran, SANS attendre : la bitmap si elle est
        /// prête ; sinon son aperçu basse qualité (ou null s'il n'existe pas
        /// encore), « pending » vrai, et le décodage part en arrière-plan.</summary>
        public static Bitmap Screen(ProjectImage stored, out bool pending)
        {
            pending = false;
            // Son poids, pas ses octets : une image qui dort dans le .plot est lue par le fil du décodage, pas ici (A10 b, 06/12).
            if (stored == null || stored.Length == 0) return null;
            object cached;
            if (Cache.TryGetValue(stored, out cached)) return cached as Bitmap;
            if (Synchronous) return For(stored);
            pending = true;
            lock (Waiting)
            {
                if (Waiting.Add(stored)) Queue.Add(stored);
                else if (Queue.Remove(stored)) Queue.Add(stored); // redemandée : elle repasse devant
                if (_workers < MaxWorkers)
                {
                    _workers++;
                    Task.Run((Action)Work);
                }
            }
            return Placeholder(stored);
        }

        /// <summary>L'aperçu décodé d'une image (minuscule : décodé sur place), ou null.</summary>
        public static Bitmap Placeholder(ProjectImage stored)
        {
            if (stored == null || stored.Preview == null) return null;
            object cached;
            if (Placeholders.TryGetValue(stored, out cached)) return cached as Bitmap;
            var bitmap = TryDecode(stored.Preview, 0);
            try { Placeholders.Add(stored, (object)bitmap ?? Unreadable); }
            catch (ArgumentException) { }
            return bitmap;
        }

        private static void Work()
        {
            while (true)
            {
                ProjectImage stored;
                lock (Waiting)
                {
                    if (Queue.Count == 0) { _workers--; return; }
                    stored = Queue[Queue.Count - 1];
                    Queue.RemoveAt(Queue.Count - 1);
                }
                Bitmap bitmap = null;
                try
                {
                    bitmap = DecodeForScreen(stored);
                    EnsurePreview(stored, bitmap);
                    stored.Alpha(); // le tracé d'une image détourée (ombre, bordure, contour), calculé ici plutôt que sur le fil de l'interface
                }
                catch (Exception) { bitmap = null; }
                var decoded = bitmap;
                Dispatcher.UIThread.Post(delegate
                {
                    object already;
                    if (!Cache.TryGetValue(stored, out already))
                    {
                        try { Cache.Add(stored, (object)decoded ?? Unreadable); }
                        catch (ArgumentException) { }
                    }
                    lock (Waiting) Waiting.Remove(stored);
                    var handler = Ready;
                    if (handler != null) handler();
                });
            }
        }

        /// <summary>Fabrique l'aperçu d'une image qui n'en a pas, depuis sa
        /// bitmap décodée : réduite à PreviewSide, encodée en WebP (un à deux
        /// Ko, transparence gardée). Le projet l'écrira à son prochain
        /// enregistrement — rien n'est marqué « modifié » pour si peu.</summary>
        public static void EnsurePreview(ProjectImage stored, Bitmap bitmap)
        {
            if (stored == null || stored.Preview != null || bitmap == null) return;
            try
            {
                var size = bitmap.PixelSize;
                if (size.Width <= 0 || size.Height <= 0) return;
                var scale = Math.Min(1.0, (double)PreviewSide / Math.Max(size.Width, size.Height));
                var target = new PixelSize(Math.Max(1, (int)Math.Round(size.Width * scale)), Math.Max(1, (int)Math.Round(size.Height * scale)));
                byte[] png;
                using (var small = bitmap.CreateScaledBitmap(target, BitmapInterpolationMode.MediumQuality))
                using (var buffer = new MemoryStream())
                {
                    small.Save(buffer);
                    png = buffer.ToArray();
                }
                using (var decoded = SkiaSharp.SKBitmap.Decode(png))
                {
                    if (decoded == null) return;
                    using (var image = SkiaSharp.SKImage.FromBitmap(decoded))
                    using (var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Webp, 70))
                        if (data != null) stored.Preview = data.ToArray();
                }
            }
            catch (Exception) { } // sans aperçu, la page montre un fond neutre le temps du décodage
        }

        // ============================================================ retouches (lot E, 07/12/2026)

        private sealed class RetouchedSet
        {
            public readonly List<KeyValuePair<string, Bitmap>> Kept = new List<KeyValuePair<string, Bitmap>>();
        }

        private static readonly ConditionalWeakTable<ProjectImage, RetouchedSet> RetouchedOnes = new ConditionalWeakTable<ProjectImage, RetouchedSet>();

        /// <summary>Combien de variantes retouchées d'une même image restent en
        /// mémoire : la même image posée plusieurs fois avec des réglages
        /// différents, et les dernières positions d'un curseur qu'on mène.</summary>
        private const int MaxRetouched = 4;

        /// <summary>L'image d'écran RETOUCHÉE (luminosité, contraste, niveaux de
        /// gris) : les pixels de la bitmap décodée, passés par la table des
        /// retouches du cœur — la même que celle du PDF. Gardée avec l'image
        /// (table faible), par réglage ; « source » sans retouche si le calcul
        /// échoue. Ne touche jamais à la bitmap d'origine.</summary>
        public static Bitmap Retouched(ProjectImage stored, Bitmap source, ImageRetouch retouch)
        {
            if (stored == null || source == null || retouch == null || retouch.IsNone) return source;
            RetouchedSet set;
            lock (RetouchedOnes)
            {
                if (!RetouchedOnes.TryGetValue(stored, out set))
                {
                    set = new RetouchedSet();
                    try { RetouchedOnes.Add(stored, set); }
                    catch (ArgumentException) { }
                }
            }
            var key = retouch.Key;
            lock (set)
            {
                for (var i = 0; i < set.Kept.Count; i++)
                    if (set.Kept[i].Key == key)
                    {
                        var found = set.Kept[i];
                        if (i != set.Kept.Count - 1) { set.Kept.RemoveAt(i); set.Kept.Add(found); } // la dernière servie reste la plus longtemps
                        return found.Value ?? source;
                    }
            }
            var made = Retouch(source, retouch);
            lock (set)
            {
                set.Kept.Add(new KeyValuePair<string, Bitmap>(key, made));
                while (set.Kept.Count > MaxRetouched) set.Kept.RemoveAt(0); // les bitmaps partent avec le ramasse-miettes : une page peut encore en tenir une
            }
            return made ?? source;
        }

        private static Bitmap Retouch(Bitmap source, ImageRetouch retouch)
        {
            try
            {
                var size = source.PixelSize;
                if (size.Width <= 0 || size.Height <= 0) return null;
                var stride = size.Width * 4;
                var pixels = new byte[stride * size.Height];
                var target = new WriteableBitmap(size, new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
                using (var locked = target.Lock())
                {
                    // La bitmap source se copie dans le tampon de la cible, convertie à son format (BVRA prémultiplié).
                    source.CopyPixels(locked, Avalonia.Platform.AlphaFormat.Premul);
                    for (var y = 0; y < size.Height; y++)
                        System.Runtime.InteropServices.Marshal.Copy(locked.Address + y * locked.RowBytes, pixels, y * stride, stride);
                    retouch.ApplyPremultiplied(pixels, size.Width * size.Height, false);
                    for (var y = 0; y < size.Height; y++)
                        System.Runtime.InteropServices.Marshal.Copy(pixels, y * stride, locked.Address + y * locked.RowBytes, stride);
                }
                return target;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Une VIGNETTE de l'image (14/10, 1.0.6) : décodée une fois
        /// à la largeur demandée et gardée avec l'image (table faible, comme
        /// la bitmap pleine). La bibliothèque des fiches en rebâtit ses tuiles
        /// à chaque recherche, tri ou changement : sur le Serment (vingt
        /// portraits de 3 000 à 5 000 px, 43 Mo), chaque reconstruction
        /// redécodait tout — d'où la bibliothèque qui ramait.</summary>
        public static Bitmap Thumbnail(ProjectImage stored, int width)
        {
            if (stored == null || stored.Bytes == null || width <= 0) return null;
            Dictionary<int, object> sizes;
            lock (Thumbnails)
            {
                if (!Thumbnails.TryGetValue(stored, out sizes))
                {
                    sizes = new Dictionary<int, object>();
                    try { Thumbnails.Add(stored, sizes); }
                    catch (ArgumentException) { }
                }
            }
            object cached;
            lock (sizes)
            {
                if (sizes.TryGetValue(width, out cached)) return cached as Bitmap;
            }
            // Jamais agrandie : une image plus étroite que la vignette est
            // décodée telle quelle.
            var pixelWidth = ImageHeader.PixelWidth(stored.Bytes);
            var bitmap = TryDecode(stored.Bytes, pixelWidth > 0 && pixelWidth <= width ? 0 : width);
            lock (sizes) { sizes[width] = (object)bitmap ?? Unreadable; }
            return bitmap;
        }

        private static readonly ConditionalWeakTable<ProjectImage, Dictionary<int, object>> Thumbnails = new ConditionalWeakTable<ProjectImage, Dictionary<int, object>>();

        /// <summary>Décode des octets d'image ; decodeWidth > 0 = réduite à
        /// cette largeur. Null si illisible.</summary>
        public static Bitmap TryDecode(byte[] bytes, int decodeWidth)
        {
            try
            {
                bytes = ImageImport.ScreenBytes(bytes); // un SVG se montre par son tirage (A5 bis, 06/12)
                using (var stream = new MemoryStream(bytes))
                    return decodeWidth > 0 ? Bitmap.DecodeToWidth(stream, decodeWidth) : new Bitmap(stream);
            }
            catch { return null; }
        }

        public static int PixelWidthOf(byte[] bytes)
        {
            return ImageHeader.PixelWidth(bytes);
        }
    }
}
