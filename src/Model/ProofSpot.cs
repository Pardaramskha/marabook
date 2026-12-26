using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>UN « IGNORER ICI » ENREGISTRÉ (01/12/2026, Rémi : « tu peux enregistrer les ignorés ici ») :
    /// un signalement précis du correcteur, tu dans un écrit, qui survit à la fermeture. Il est ancré au
    /// TEXTE de son paragraphe (une empreinte), pas à son rang : insérer ou retirer des paragraphes avant
    /// lui ne le réveille pas ; retoucher le paragraphe lui-même le réveille — le texte n'est plus celui
    /// qu'on avait jugé. Champ optionnel « proofHere » du .plot, sans changement de version.</summary>
    public sealed class ProofSpot
    {
        public string Rule = "";      // le RuleId du signalement
        public string Word = "";      // son mot, s'il en a un
        public int Start;             // offset plat dans le paragraphe
        public string Anchor = "";    // l'empreinte du texte du paragraphe
        public string Excerpt = "";   // le passage visé, pour la « Liste des ignorés »
        public string Message = "";   // ce que disait le correcteur

        /// <summary>La clé de session du signalement d'origine — jamais enregistrée.</summary>
        public string SessionKey;

        /// <summary>L'empreinte d'un paragraphe : FNV-1a de son texte plat, en hexadécimal.</summary>
        public static string AnchorOf(string paragraphText)
        {
            unchecked
            {
                var hash = (ulong)1469598103934665603;
                foreach (var c in paragraphText ?? "")
                {
                    hash ^= c;
                    hash *= 1099511628211;
                }
                return hash.ToString("x16");
            }
        }

        public bool Same(ProofSpot other)
        {
            return other != null && Rule == other.Rule && Word == other.Word && Start == other.Start && Anchor == other.Anchor;
        }

        /// <summary>Le rang du paragraphe que vise ce point dans le document, ou -1 s'il n'y est plus.</summary>
        public int ParagraphIn(TextDocument document)
        {
            if (document == null) return -1;
            for (var i = 0; i < document.Paragraphs.Count; i++)
                if (AnchorOf(PivotEdit.FlatText(document.Paragraphs[i])) == Anchor) return i;
            return -1;
        }

        /// <summary>Retire les points dont le paragraphe n'existe plus dans le document (à l'ouverture
        /// d'un écrit : ce qui a été récrit depuis n'a plus rien à taire). Rend le nombre retiré.</summary>
        public static int Prune(List<ProofSpot> spots, TextDocument document)
        {
            if (spots == null || spots.Count == 0 || document == null) return 0;
            var anchors = new HashSet<string>(StringComparer.Ordinal);
            foreach (var paragraph in document.Paragraphs) anchors.Add(AnchorOf(PivotEdit.FlatText(paragraph)));
            return spots.RemoveAll(delegate(ProofSpot spot) { return !anchors.Contains(spot.Anchor); });
        }
    }
}
