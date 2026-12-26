using System;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace Marabook.App
{
    /// <summary>LA TOUCHE « &lt; &gt; » SUR macOS (23/12/2026, Rémi : « Cmd+&lt;,
    /// utilisé par une autre app, ouvre aussi la recherche rapide »). Avalonia
    /// nomme une touche de ponctuation d'après le CARACTÈRE qu'elle frappe, avec
    /// la table d'un clavier américain — où « &lt; » est la majuscule de « , » et
    /// « &gt; » celle de « . ». Sur un clavier français, la touche « &lt; &gt; » (à
    /// côté de Maj) devenait donc « OemComma » : ⌘&lt; valait ⌘, et ouvrait
    /// « Ouvrir par le nom ». Windows, lui, la nomme Oem102. On corrige à la
    /// source — l'événement brut, avant les raccourcis de fenêtre, que le
    /// clavier d'Avalonia sert avant tout KeyDown — pour que toute l'app
    /// (raccourcis, enregistreur des Préférences) lise Oem102 comme sous Windows.</summary>
    public static class MacKeys
    {
        private static bool _installed;

        public static void Install()
        {
            if (_installed || !AppPlatform.IsMac) return;
            _installed = true;
            // InputManager n'est pas public (voir TipDiagnostics) : par réflexion.
            try
            {
                var manager = typeof(InputElement).Assembly.GetType("Avalonia.Input.InputManager");
                var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var instance = manager == null ? null : manager.GetProperty("Instance", flags).GetValue(null);
                var before = instance == null ? null : manager.GetProperty("PreProcess", flags).GetValue(instance) as IObservable<RawInputEventArgs>;
                if (before != null) before.Subscribe(new Watch());
            }
            catch (Exception) { }
        }

        /// <summary>La touche qu'Avalonia a nommée, remise à son vrai nom : une
        /// « virgule » ou un « point » qui frappe « &lt; » ou « &gt; » ailleurs
        /// qu'à la place de la virgule ou du point est la touche « &lt; &gt; ».</summary>
        public static Key Resolve(Key key, PhysicalKey physical, string symbol)
        {
            if (key != Key.OemComma && key != Key.OemPeriod) return key;
            if (physical == PhysicalKey.Comma || physical == PhysicalKey.Period) return key; // le clavier américain : Maj+, et Maj+.
            if (physical == PhysicalKey.IntlBackslash || physical == PhysicalKey.Backquote) return Key.Oem102;
            return symbol == "<" || symbol == ">" ? Key.Oem102 : key;
        }

        private sealed class Watch : IObserver<RawInputEventArgs>
        {
            // Les propriétés d'un événement clavier brut ne sont pas publiques non plus : lues une fois.
            private static readonly System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            private static readonly System.Reflection.PropertyInfo KeyOf = typeof(RawKeyEventArgs).GetProperty("Key", Flags);
            private static readonly System.Reflection.PropertyInfo PhysicalOf = typeof(RawKeyEventArgs).GetProperty("PhysicalKey", Flags);
            private static readonly System.Reflection.PropertyInfo SymbolOf = typeof(RawKeyEventArgs).GetProperty("KeySymbol", Flags);

            public void OnCompleted() { }
            public void OnError(Exception error) { }
            public void OnNext(RawInputEventArgs value)
            {
                var raw = value as RawKeyEventArgs;
                if (raw == null || KeyOf == null || !KeyOf.CanWrite) return;
                try
                {
                    var key = (Key)KeyOf.GetValue(raw);
                    if (key != Key.OemComma && key != Key.OemPeriod) return;
                    var physical = PhysicalOf == null ? PhysicalKey.None : (PhysicalKey)PhysicalOf.GetValue(raw);
                    var symbol = SymbolOf == null ? null : SymbolOf.GetValue(raw) as string;
                    var real = Resolve(key, physical, symbol);
                    if (real != key) KeyOf.SetValue(raw, real);
                }
                catch (Exception) { }
            }
        }
    }
}
