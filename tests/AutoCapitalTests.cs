using Marabook.Correction;

namespace Marabook.Tests
{
    /// <summary>C52 — la majuscule automatique en début de phrase (24/10,
    /// 1.0.6) : la lettre visée et sa capitale, accents compris.</summary>
    public static class AutoCapitalTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C52 — majuscule automatique en début de phrase (1.0.6)");
            Case(t, "bonjour ", 8, 0, 'B', "espace après le premier mot du paragraphe");
            Case(t, "élan", 4, -1, '\0', "en cours de frappe (lettre) : rien encore — la capitale attend la fin du mot");
            Case(t, "élan ", 5, 0, 'É', "…l'espace la pose, accent compris");
            Case(t, "élan,", 5, 0, 'É', "…une ponctuation aussi");
            Case(t, "e ", 2, 0, 'E', "une lettre seule suivie d'un espace");
            Case(t, "Il dort. puis ", 14, 9, 'P', "après un point");
            Case(t, "Il dort ! puis ", 15, 10, 'P', "après un point d'exclamation");
            Case(t, "Oui… non ", 9, -1, '\0', "pas après des points de suspension : la phrase peut continuer (24/12)");
            Case(t, "Oui ? non ", 10, 6, 'N', "après une fine et un point d'interrogation");
            Case(t, "Il dort, puis ", 14, -1, '\0', "pas après une virgule");
            Case(t, "Il a dit : non ", 15, -1, '\0', "pas après un deux-points");
            Case(t, "« Viens ! » dit ", 16, -1, '\0', "pas après la fermeture d'une réplique : c'est une incise (24/12)");
            Case(t, "— bonjour ", 10, 2, 'B', "une réplique au tiret");
            Case(t, "l'été ", 6, 0, 'L', "l'apostrophe fait partie du mot : L'été");
            Case(t, "peut-être ", 10, 0, 'P', "le trait d'union aussi");
            Case(t, "2024 fut ", 9, -1, '\0', "un chiffre en tête : rien");
            Case(t, "Bonjour ", 8, -1, '\0', "déjà une capitale : rien");
            Case(t, "bonjour tout", 8, 0, 'B', "le caret après l'espace du premier mot, du texte après");
            Case(t, "bonjour tout", 7, -1, '\0', "le caret au bout du mot, sans séparateur tapé : rien");
            Case(t, "Il dort. (puis ", 15, 10, 'P', "une parenthèse ouverte se saute");
            Case(t, "", 0, -1, '\0', "vide : rien");
            Case(t, "ßen ", 4, -1, '\0', "une lettre sans capitale propre (ß) : rien");

            // 24/12 (revue 2.0.0) : la capitale abîmait les dialogues. Elle ne
            // se pose plus après un guillemet fermant, après « … », après
            // « ? » ou « ! » dans une réplique, ni après une abréviation.
            Case(t, "— Tu viens ? demanda-t-il ", 26, -1, '\0', "réplique au tiret : l'incise après « ? » reste en bas de casse");
            Case(t, "— Viens ! cria-t-elle ", 22, -1, '\0', "…après « ! » aussi");
            Case(t, "– Tu viens ? demanda ", 21, -1, '\0', "…au demi-cadratin aussi");
            Case(t, "- Tu viens ? demanda ", 21, -1, '\0', "…et au trait d'union suivi d'une espace");
            Case(t, "— Tu viens. demain ", 19, 12, 'D', "dans une réplique, le point ordinaire ouvre toujours une phrase");
            Case(t, "« Viens ! » dit-elle ", 21, -1, '\0', "après « ! » » : rien");
            Case(t, "« Viens. » puis ", 16, -1, '\0', "après « . » » : rien non plus, quelle que soit la ponctuation");
            Case(t, "“Viens !” dit ", 14, -1, '\0', "guillemet anglais fermant : rien");
            Case(t, "\"Viens !\" dit ", 14, -1, '\0', "guillemet droit fermant : rien");
            Case(t, "« Tu viens ? demanda ", 21, -1, '\0', "guillemet encore ouvert : « ? » ne ferme pas la réplique");
            Case(t, "Il dit : « Viens ! puis ", 24, -1, '\0', "…ouvert en cours de paragraphe aussi");
            Case(t, "\"Viens ! puis ", 14, -1, '\0', "guillemet droit encore ouvert");
            Case(t, "« Viens ! » Il dort ! puis ", 27, 22, 'P', "la réplique refermée, la narration reprend ses droits");
            Case(t, "Elle hésita… puis ", 18, -1, '\0', "« … » : la phrase continue");
            Case(t, "Elle hésita... puis ", 20, -1, '\0', "trois points tapés : pareil");
            Case(t, "Des fruits, etc. mais ", 22, -1, '\0', "abréviation : etc.");
            Case(t, "Voir p. douze ", 14, -1, '\0', "abréviation : p.");
            Case(t, "cf. plus ", 9, -1, '\0', "abréviation : cf. (en tête de paragraphe)");
            Case(t, "Selon M. dupont ", 16, -1, '\0', "abréviation : M.");
            Case(t, "Selon MM. dupont ", 17, -1, '\0', "abréviation : MM.");
            Case(t, "Voir chap. trois ", 17, -1, '\0', "abréviation : chap.");
            Case(t, "Voir vol. deux ", 15, -1, '\0', "abréviation : vol.");
            Case(t, "Par ex. ceci ", 13, -1, '\0', "abréviation : ex.");
            Case(t, "Il fit un stop. puis ", 21, 16, 'P', "un mot qui FINIT comme une abréviation n'en est pas une");
            Case(t, "« bonjour ", 10, 2, 'B', "premier mot d'une réplique, après le guillemet ouvrant");
            Case(t, "Il dit : « oui ", 15, -1, '\0', "guillemet ouvrant après un deux-points : rien (comme avant)");
            Case(t, "Il dort. « puis ", 16, 11, 'P', "guillemet ouvrant après un point : la réplique commence");
            Case(t, "Il dort. \"puis ", 15, 10, 'P', "…au guillemet droit ouvrant aussi");
        }

        private static void Case(Harness t, string flat, int caret, int expectedIndex, char expectedUpper, string label)
        {
            char upper;
            var index = AutoCapital.Find(flat, caret, out upper);
            t.Equal(expectedIndex, index, label + " — offset");
            if (expectedIndex >= 0) t.Equal(expectedUpper, upper, label + " — capitale");
        }
    }
}
