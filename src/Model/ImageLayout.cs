using System;

namespace Marabook.Model
{
    /// <summary>Le placement d'une image dans un écrit (refonte des images,
    /// 0.50.0). L'image reste ANCRÉE dans le texte par son run (TextRun.ImageId,
    /// un offset plat, comme un appel de note) : c'est l'ancre qui décide de la
    /// page. Sa position, elle, se donne dans la ZONE DE TEXTE de cette page —
    /// X et Y en pixels depuis le coin haut-gauche du bloc de texte — ou reste
    /// ATTACHÉE à la ligne de l'ancre (Y nul) : l'image suit alors le texte,
    /// juste sous la ligne qui porte l'ancre (à sa place quand la ligne est
    /// vide, cas d'un paragraphe réduit à l'image). Les raccourcis d'alignement
    /// posent X ou Y ; le glisser-déposer aussi. Rien ne verrouille l'image.
    ///
    /// Habillage : « exclude » (le texte au-dessus et en dessous) ou « wrap »
    /// (le texte de part et d'autre, dans les limites de la zone de texte).
    /// Free : le placement libre sort de la zone de texte (jusqu'aux bords de
    /// la page). Les aides de géométrie sont pures (testables sans WPF).</summary>
    public class ImageLayout
    {
        public const string WrapExclude = "exclude";
        public const string WrapAround = "wrap";

        /// <summary>Le pas de la grille de placement : 0,5 cm.</summary>
        public const double GridStepPx = 5 * 96 / 25.4;

        /// <summary>Taille minimale d'une image redimensionnée, en px.</summary>
        public const double MinSizePx = 16;

        /// <summary>Le nom de fichier d'origine (affichage, enregistrement).</summary>
        public string Name;

        /// <summary>Taille affichée en px ; 0 = naturelle (calculée à la
        /// composition depuis les pixels de l'image, réduite à la colonne).</summary>
        public double Width, Height;

        /// <summary>Position dans la zone de texte de la page de l'ancre, en px.
        /// X nul = centrée ; Y nul = attachée à la ligne de l'ancre.</summary>
        public double? X, Y;

        public string Wrap = WrapExclude;
        public bool Free;

        // ============================================================ lot B (05/12/2026)
        //
        // DEUX MODES (voulu par Rémi) : l'image SIMPLE — celle de toujours, rien
        // de ce qui suit le trait « cadre » n'a cours — et l'image EN CADRE
        // (mode avancé, Framed) : le cadre et son contenu sont deux choses, à
        // la manière d'InDesign. Les réglages du cadre restent en mémoire quand
        // on repasse en simple : ils dorment, et reviennent avec le cadre.

        /// <summary>Le texte alternatif (lecteurs d'écran, EPUB) — les deux modes.</summary>
        public string Alt;

        /// <summary>La légende et le crédit, posés sous l'image — les deux modes.</summary>
        public string Caption, Credit;

        // ---- le cadre

        /// <summary>UN EMPLACEMENT D'IMAGE (lot D, 05/12) : un cadre vide, à
        /// remplir. C'est l'identifiant d'image de son run — aucune image du
        /// magasin ne le porte ; il ne s'imprime ni ne s'exporte.</summary>
        public const string SlotId = "emplacement";

        /// <summary>UN BLOC DE TEXTE (lot D, 05/12) : exergue, encadré ou chapô —
        /// un texte court posé dans la page comme une image. C'est l'identifiant
        /// d'image de son run ; le texte et le genre sont ici (TextBlocks).</summary>
        public const string BlockId = "bloc";
        public const string BlockPull = "pull"; // exergue : grand, en italique, centré, entre deux filets
        public const string BlockBox = "box";   // encadré : sur un fond, son premier paragraphe en titre
        public const string BlockLead = "lead"; // chapô : en gras, un peu plus grand que le corps

        /// <summary>Le texte d'un bloc de texte (un paragraphe par ligne).</summary>
        public string Text;
        /// <summary>Le genre du bloc ; null = exergue.</summary>
        public string BlockKind;
        /// <summary>La hauteur d'un bloc de texte TIRÉE À LA MAIN, en px (06/12,
        /// Rémi) ; 0 = elle suit son texte. Fixée, le bloc garde sa taille quel
        /// que soit son texte : ce qui n'y tient pas ne se montre pas (un
        /// repère rouge le signale à l'écran), comme un bloc en excès d'InDesign.</summary>
        public double BlockHeight;

        public string ActiveBlockKind { get { return BlockKind == BlockBox || BlockKind == BlockLead ? BlockKind : BlockPull; } }

        public const string FitFill = "fill"; // le contenu REMPLIT le cadre, le surplus est rogné
        public const string FitWhole = "fit"; // le contenu tient ENTIER dans le cadre

        /// <summary>L'image est un CADRE (mode avancé).</summary>
        public bool Framed;

        /// <summary>Comment le contenu s'ajuste au cadre.</summary>
        public string Fit = FitFill;

        /// <summary>Le grossissement du contenu par-dessus l'ajustement (1 = ajusté, jamais moins).</summary>
        public double Zoom = 1;

        /// <summary>Où le contenu se tient dans le cadre quand il en dépasse ou
        /// qu'il y flotte : 0 = calé à gauche / en haut, 0,5 = centré, 1 = à droite / en bas.</summary>
        public double PanX = 0.5, PanY = 0.5;

        /// <summary>La rotation du cadre autour de son centre, en degrés, sens horaire.</summary>
        public double Rotation;

        public bool FlipH, FlipV;

        /// <summary>Verrouillée : ni glissée, ni redimensionnée, ni supprimée sur la page.</summary>
        public bool Locked;

        /// <summary>Les marges d'habillage par côté, en px ; null = la marge de toujours (6 px).</summary>
        public double? GapLeft, GapTop, GapRight, GapBottom;

        /// <summary>La bordure : épaisseur en px (0 = aucune) et couleur « #RRGGBB » (null = noir).</summary>
        public double BorderWidth;
        public string BorderColor;

        /// <summary>Le rayon des coins arrondis, en px.</summary>
        public double Corner;

        /// <summary>L'ombre portée : sa force, de 0 (aucune) à 1.</summary>
        public double Shadow;

        /// <summary>L'opacité, de 0 à 1.</summary>
        public double Opacity = 1;

        // ---- lot E (07/12) : les retouches légères, non destructives. Réglages du mode cadre, qui dorment en mode simple.

        /// <summary>La luminosité, de -100 à 100 (0 = l'image telle quelle).</summary>
        public double Brightness;
        /// <summary>Le contraste, de -100 à 100 (0 = l'image telle quelle).</summary>
        public double Contrast;
        /// <summary>L'image est montrée et imprimée en niveaux de gris.</summary>
        public bool Gray;

        /// <summary>« Derrière le texte » et « devant le texte » : le texte ne s'écarte pas (cadre seulement).</summary>
        public const string WrapBehind = "behind";
        public const string WrapFront = "front";

        /// <summary>« Au contour » (lot C, 05/12) : le texte suit le tracé d'une image détourée (cadre seulement).</summary>
        public const string WrapContour = "contour";

        // ---- B3 bis (05/12)

        /// <summary>La légende est numérotée : « Figure 3 — … » (les deux modes).</summary>
        public bool Numbered;

        /// <summary>Le mot qui précède le numéro d'une légende numérotée.</summary>
        public const string FigureWord = "Figure";

        // ---- lot C (05/12) : le placement dans la page. Réglages du mode cadre, qui dorment en mode simple.

        /// <summary>HORS-TEXTE : l'image a sa page à elle, sans folio ni en-tête,
        /// insérée après la page de son ancre. « area » : dans les marges ;
        /// « page » : pleine page, à fond perdu ; « spread » : en double page
        /// (elle attend la prochaine page de gauche). null = dans le texte.</summary>
        public string Plate;
        public const string PlateArea = "area";
        public const string PlatePage = "page";
        public const string PlateSpread = "spread";

        /// <summary>L'ancrage vertical qui TIENT : collée en haut ou en bas de
        /// la zone de texte de sa page, quoi que devienne le texte. null = libre.</summary>
        public string PinV;
        public const string PinTop = "top";
        public const string PinBottom = "bottom";
        /// <summary>« Dans la ligne » : l'image est un caractère de sa ligne, posée sur la ligne de base.</summary>
        public const string PinLine = "line";

        /// <summary>L'ancrage horizontal EN MIROIR selon le folio : « outer »
        /// (bord extérieur de la zone de texte), « inner » (bord de la
        /// reliure), « margin » (dans la marge extérieure, à côté du texte). null = libre.</summary>
        public string PinH;
        public const string PinOuter = "outer";
        public const string PinInner = "inner";
        public const string PinMargin = "margin";

        /// <summary>Sur combien de COLONNES l'image s'étend (lot D, 05/12),
        /// dans un texte en colonnes : 0 ou 1 = la colonne de son ancre.</summary>
        public int ColumnSpan;

        /// <summary>Le nombre de colonnes que l'image couvre vraiment : un
        /// hors-texte, une image dans la ligne ou en placement libre ne
        /// suivent pas les colonnes. Vaut pour l'image simple comme pour le cadre.</summary>
        public int ActiveSpan
        {
            get { return !IsPlate && !IsInline && !Free && ColumnSpan > 1 ? ColumnSpan : 1; }
        }

        /// <summary>De combien une image à fond perdu dépasse la page finie : 5 mm, de quoi couvrir tout fond perdu d'imprimeur.</summary>
        public const double BleedPx = 5 * PageSetup.PxPerMm;

        public string ActivePlate
        {
            get { return Framed && (Plate == PlateArea || Plate == PlatePage || Plate == PlateSpread) ? Plate : null; }
        }

        public bool IsPlate { get { return ActivePlate != null; } }

        public string ActivePinV
        {
            get { return Framed && !IsPlate && (PinV == PinTop || PinV == PinBottom || PinV == PinLine) ? PinV : null; }
        }

        public string ActivePinH
        {
            get { return Framed && !IsPlate && !IsInline && (PinH == PinOuter || PinH == PinInner || PinH == PinMargin) ? PinH : null; }
        }

        public bool IsInline { get { return Framed && !IsPlate && PinV == PinLine; } }

        /// <summary>La composition décide SEULE de la place de l'image (hors-texte, dans la ligne) : elle ne se glisse pas.</summary>
        public bool IsFixed { get { return IsPlate || IsInline; } }

        /// <summary>La légende telle qu'elle se compose : « Figure 3 — … » quand elle est numérotée (figure &gt; 0).</summary>
        public string CaptionText(int figure)
        {
            var caption = string.IsNullOrWhiteSpace(Caption) ? "" : Caption.Replace("\r", " ").Replace("\n", " ").Trim();
            if (!Numbered || figure <= 0) return caption;
            var label = FigureWord + "\u00A0" + figure.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return caption.Length == 0 ? label : label + " — " + caption;
        }

        /// <summary>L'image suit sa ligne (pas d'ordonnée écrite, pas d'ancrage vertical).</summary>
        public bool IsAttached { get { return !Y.HasValue && ActivePinV == null; } }

        /// <summary>L'habillage qui a cours : une image simple ne passe ni devant ni derrière le texte, et ne se contourne pas.</summary>
        public string ActiveWrap
        {
            get { return !Framed && (Wrap == WrapBehind || Wrap == WrapFront || Wrap == WrapContour) ? WrapExclude : (Wrap ?? WrapExclude); }
        }

        public bool IsWrap { get { var wrap = ActiveWrap; return wrap == WrapAround || wrap == WrapContour; } }

        public bool IsContour { get { return ActiveWrap == WrapContour; } }

        /// <summary>Le texte traverse l'image (devant ou derrière) : elle n'est pas un obstacle.</summary>
        public bool IsThrough { get { var wrap = ActiveWrap; return wrap == WrapBehind || wrap == WrapFront; } }

        public bool IsFront { get { return ActiveWrap == WrapFront; } }

        public bool IsLocked { get { return Framed && Locked; } }

        /// <summary>La marge d'habillage d'un côté (0 gauche, 1 haut, 2 droite, 3 bas).</summary>
        public double GapOf(int side, double usual)
        {
            if (!Framed) return usual;
            var value = side == 0 ? GapLeft : side == 1 ? GapTop : side == 2 ? GapRight : GapBottom;
            return value.HasValue ? Math.Max(0, value.Value) : usual;
        }

        public bool HasCaption { get { return Numbered || !string.IsNullOrWhiteSpace(Caption) || !string.IsNullOrWhiteSpace(Credit); } }

        /// <summary>Passe du cadre à l'image simple, ou l'inverse. En redevenant
        /// simple, l'image reprend ses proportions (un cadre peut être plus
        /// large ou plus haut que son contenu ; une image simple, étirée, serait
        /// déformée) — la largeur est gardée.</summary>
        public void SetFramed(bool framed, int pixelWidth, int pixelHeight)
        {
            if (Framed == framed) return;
            Framed = framed;
            if (!framed && Width > 0 && pixelWidth > 0 && pixelHeight > 0)
                Height = Width * pixelHeight / pixelWidth;
        }

        public ImageLayout Clone()
        {
            return (ImageLayout)MemberwiseClone();
        }

        public bool SameAs(ImageLayout other)
        {
            if (other == null) return false;
            return Name == other.Name && (Text ?? "") == (other.Text ?? "") && (BlockKind ?? "") == (other.BlockKind ?? "")
                && Close(Width, other.Width) && Close(Height, other.Height) && Close(BlockHeight, other.BlockHeight)
                && CloseOpt(X, other.X) && CloseOpt(Y, other.Y)
                && Wrap == other.Wrap && Free == other.Free
                && (Alt ?? "") == (other.Alt ?? "") && (Caption ?? "") == (other.Caption ?? "") && (Credit ?? "") == (other.Credit ?? "")
                && Framed == other.Framed && Fit == other.Fit && Close(Zoom, other.Zoom)
                && Close(PanX, other.PanX) && Close(PanY, other.PanY) && Close(Rotation, other.Rotation)
                && FlipH == other.FlipH && FlipV == other.FlipV && Locked == other.Locked
                && CloseOpt(GapLeft, other.GapLeft) && CloseOpt(GapTop, other.GapTop)
                && CloseOpt(GapRight, other.GapRight) && CloseOpt(GapBottom, other.GapBottom)
                && Close(BorderWidth, other.BorderWidth) && (BorderColor ?? "") == (other.BorderColor ?? "")
                && Close(Corner, other.Corner) && Close(Shadow, other.Shadow) && Close(Opacity, other.Opacity)
                && Numbered == other.Numbered && (Plate ?? "") == (other.Plate ?? "")
                && (PinV ?? "") == (other.PinV ?? "") && (PinH ?? "") == (other.PinH ?? "")
                && ColumnSpan == other.ColumnSpan
                && Close(Brightness, other.Brightness) && Close(Contrast, other.Contrast) && Gray == other.Gray;
        }

        private static bool Close(double a, double b) { return Math.Abs(a - b) < 0.01; }

        /// <summary>Le même placement, à la valeur près — sans la tolérance de
        /// SameAs. Un curseur mené lentement change un réglage de moins d'un
        /// centième à la fois : SameAs le disait « inchangé », le réglage
        /// bougeait sans que la page le suive (l'ombre restée après un retour
        /// à zéro, 05/12).</summary>
        public bool Identical(ImageLayout other)
        {
            if (other == null) return false;
            foreach (var field in typeof(ImageLayout).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                if (!object.Equals(field.GetValue(this), field.GetValue(other))) return false;
            return true;
        }

        private static bool CloseOpt(double? a, double? b)
        {
            if (!a.HasValue || !b.HasValue) return a.HasValue == b.HasValue;
            return Close(a.Value, b.Value);
        }

        // ============================================================ géométrie pure

        /// <summary>La valeur aimantée au pas de la grille.</summary>
        public static double Snap(double value, double step)
        {
            if (step <= 0) return value;
            return Math.Round(value / step) * step;
        }

        /// <summary>La taille affichée d'une image : celle du placement, sinon
        /// ses pixels (à 96 dpi), sinon un cadre de substitution. pixelWidth /
        /// pixelHeight : les dimensions lues par le codec (0 = illisible).
        /// (Sortie du compositeur le 05/12 : le contrôle de résolution d'avant
        /// export en a besoin sans composer.)</summary>
        public static void NaturalSize(ImageLayout layout, int pixelWidth, int pixelHeight,
            out double width, out double height)
        {
            var readable = pixelWidth > 0 && pixelHeight > 0;
            var ratio = readable ? (double)pixelHeight / pixelWidth : 2.0 / 3.0;
            if (layout.Width > 0 && layout.Height > 0) { width = layout.Width; height = layout.Height; return; }
            if (layout.Width > 0) { width = layout.Width; height = width * ratio; return; }
            if (layout.Height > 0 && ratio > 0) { height = layout.Height; width = height / ratio; return; }
            if (!readable) { width = 120; height = 80; return; }
            width = pixelWidth;
            height = width * ratio;
        }

        /// <summary>Réduit proportionnellement une taille pour qu'elle tienne
        /// dans un cadre (jamais agrandie).</summary>
        public static void FitInside(ref double width, ref double height, double maxWidth, double maxHeight)
        {
            if (width <= 0 || height <= 0) return;
            var scale = 1.0;
            if (maxWidth > 0 && width > maxWidth) scale = Math.Min(scale, maxWidth / width);
            if (maxHeight > 0 && height > maxHeight) scale = Math.Min(scale, maxHeight / height);
            if (scale < 1)
            {
                width *= scale;
                height *= scale;
            }
        }

        /// <summary>Ramène un rectangle dans un cadre (position seulement : la
        /// taille est supposée déjà réduite par FitInside).</summary>
        public static Box ClampInto(Box rect, Box area)
        {
            var x = Math.Max(area.X, Math.Min(area.Right - rect.Width, rect.X));
            var y = Math.Max(area.Y, Math.Min(area.Bottom - rect.Height, rect.Y));
            return new Box(x, y, rect.Width, rect.Height);
        }

        /// <summary>L'abscisse (dans la zone de texte) d'un alignement
        /// horizontal : « left », « center », « right ».</summary>
        public static double AlignedX(string align, double width, double areaWidth)
        {
            switch (align)
            {
                case "left": return 0;
                case "right": return Math.Max(0, areaWidth - width);
                default: return Math.Max(0, (areaWidth - width) / 2);
            }
        }

        /// <summary>L'ordonnée (dans la zone de texte) d'un alignement
        /// vertical : « top », « center », « bottom ».</summary>
        public static double AlignedY(string align, double height, double areaHeight)
        {
            switch (align)
            {
                case "top": return 0;
                case "bottom": return Math.Max(0, areaHeight - height);
                default: return Math.Max(0, (areaHeight - height) / 2);
            }
        }

        /// <summary>L'alignement horizontal que traduit une position (pour
        /// cocher le bouton du ruban), ou null quand elle n'en est aucun.</summary>
        public static string HorizontalAlignOf(double? x, double width, double areaWidth)
        {
            var value = x ?? AlignedX("center", width, areaWidth);
            const double tolerance = 0.75;
            if (Math.Abs(value - AlignedX("left", width, areaWidth)) < tolerance) return "left";
            if (Math.Abs(value - AlignedX("right", width, areaWidth)) < tolerance) return "right";
            if (Math.Abs(value - AlignedX("center", width, areaWidth)) < tolerance) return "center";
            return null;
        }

        /// <summary>L'alignement vertical que traduit une position, ou null
        /// (une image attachée à sa ligne n'en a aucun).</summary>
        public static string VerticalAlignOf(double? y, double height, double areaHeight)
        {
            if (!y.HasValue) return null;
            const double tolerance = 0.75;
            if (Math.Abs(y.Value - AlignedY("top", height, areaHeight)) < tolerance) return "top";
            if (Math.Abs(y.Value - AlignedY("bottom", height, areaHeight)) < tolerance) return "bottom";
            if (Math.Abs(y.Value - AlignedY("center", height, areaHeight)) < tolerance) return "center";
            return null;
        }

        /// <summary>Le rectangle redimensionné par une poignée (0 = haut-gauche,
        /// puis dans le sens horaire : 1 haut, 2 haut-droite, 3 droite, 4
        /// bas-droite, 5 bas, 6 bas-gauche, 7 gauche), le côté opposé fixe.
        /// Proportionnel sauf <paramref name="free"/> (Maj enfoncée) ; jamais
        /// sous MinSizePx.</summary>
        public static Box Resize(Box start, int handle, double dx, double dy, bool free)
        {
            var left = start.X;
            var top = start.Y;
            var right = start.Right;
            var bottom = start.Bottom;
            var movesLeft = handle == 0 || handle == 6 || handle == 7;
            var movesRight = handle == 2 || handle == 3 || handle == 4;
            var movesTop = handle == 0 || handle == 1 || handle == 2;
            var movesBottom = handle == 4 || handle == 5 || handle == 6;
            if (movesLeft) left = Math.Min(right - MinSizePx, left + dx);
            if (movesRight) right = Math.Max(left + MinSizePx, right + dx);
            if (movesTop) top = Math.Min(bottom - MinSizePx, top + dy);
            if (movesBottom) bottom = Math.Max(top + MinSizePx, bottom + dy);
            var width = right - left;
            var height = bottom - top;
            if (!free && start.Width > 0 && start.Height > 0)
            {
                var ratio = start.Height / start.Width;
                var horizontalOnly = movesLeft || movesRight;
                var verticalOnly = movesTop || movesBottom;
                if (horizontalOnly && verticalOnly)
                {
                    // Un coin : la plus grande variation relative gagne.
                    var byWidth = width / start.Width;
                    var byHeight = height / start.Height;
                    if (Math.Abs(byWidth - 1) >= Math.Abs(byHeight - 1)) height = width * ratio;
                    else width = height / ratio;
                }
                else if (horizontalOnly) height = width * ratio;
                else if (verticalOnly) width = height / ratio;
                if (width < MinSizePx) { width = MinSizePx; height = width * ratio; }
                if (height < MinSizePx) { height = MinSizePx; width = height / ratio; }
                // Le côté opposé reste fixe.
                if (movesLeft) left = right - width; else right = left + width;
                if (movesTop) top = bottom - height; else bottom = top + height;
            }
            return new Box(Math.Min(left, right), Math.Min(top, bottom), width, height);
        }
    }
}
