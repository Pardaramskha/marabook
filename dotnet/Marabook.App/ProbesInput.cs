using System;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;

namespace Marabook.App
{
    /// <summary>LES GESTES DES ESSAIS (24/12/2026, la Toolbox) : un clic, une
    /// touche, un texte tapé, envoyés à une fenêtre PAR SON ENTRÉE — le chemin
    /// que prennent les événements du système (test d'atteinte, focus, capture,
    /// raccourcis), pas un appel au gestionnaire du bouton. Les sondes
    /// appelaient souvent la méthode de l'outil : elles ont laissé passer un
    /// clavier qui partait dans le roman derrière une fenêtre ouverte.
    /// Sans écran, ce sont les gestes d'Avalonia.Headless ; dans une vraie
    /// fenêtre (--visible), les événements bruts d'Avalonia, fabriqués par
    /// réflexion (ces types ne sont pas publics) — pour ce banc d'essai
    /// seulement. Ce ne sont PAS des événements du système : ceux-là se jouent
    /// à la main ou par un outil du système (voir ESSAIS.md du module).</summary>
    internal static class ProbeInput
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static object _mouse;

        private static bool Headless(TopLevel top)
        {
            var impl = top.PlatformImpl;
            return impl != null && impl.GetType().FullName.IndexOf("Headless", StringComparison.Ordinal) >= 0;
        }

        private static Delegate InputOf(TopLevel top)
        {
            var impl = top.PlatformImpl;
            if (impl == null) return null;
            PropertyInfo input = null;
            foreach (var face in impl.GetType().GetInterfaces()) { input = face.GetProperty("Input", Any); if (input != null) break; }
            if (input == null) input = impl.GetType().GetProperty("Input", Any);
            return input == null ? null : input.GetValue(impl) as Delegate;
        }

        private static object Mouse()
        {
            if (_mouse != null) return _mouse;
            foreach (var ctor in typeof(MouseDevice).GetConstructors(Any))
            {
                _mouse = ctor.Invoke(new object[ctor.GetParameters().Length]);
                break;
            }
            return _mouse;
        }

        private static object Keyboard()
        {
            var property = typeof(KeyboardDevice).GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return property == null ? null : property.GetValue(null);
        }

        private static bool Send(TopLevel top, Type type, Func<ParameterInfo[], object[]> fill)
        {
            var handler = InputOf(top);
            if (handler == null) return false;
            foreach (var ctor in type.GetConstructors(Any))
            {
                var values = fill(ctor.GetParameters());
                if (values == null) continue;
                handler.DynamicInvoke(ctor.Invoke(values));
                return true;
            }
            return false;
        }

        private static bool RawPointer(TopLevel top, RawPointerEventType type, Point point, RawInputModifiers modifiers)
        {
            return Send(top, typeof(RawPointerEventArgs), delegate(ParameterInfo[] wanted)
            {
                if (wanted.Length != 6 || wanted[4].ParameterType != typeof(Point)) return null;
                return new object[] { Mouse(), (ulong)Environment.TickCount64, top, type, point, modifiers };
            });
        }

        private static bool RawKey(TopLevel top, RawKeyEventType type, Key key, RawInputModifiers modifiers)
        {
            return Send(top, typeof(RawKeyEventArgs), delegate(ParameterInfo[] wanted)
            {
                if (wanted.Length < 6 || wanted[4].ParameterType != typeof(Key)) return null;
                var values = new object[wanted.Length];
                values[0] = Keyboard();
                values[1] = (ulong)Environment.TickCount64;
                values[2] = top;
                values[3] = type;
                values[4] = key;
                values[5] = modifiers;
                // Les versions récentes ajoutent la touche physique et son symbole.
                for (var i = 6; i < wanted.Length; i++) values[i] = wanted[i].ParameterType.IsValueType ? Activator.CreateInstance(wanted[i].ParameterType) : null;
                return values;
            });
        }

        private static bool RawText(TopLevel top, string text)
        {
            return Send(top, typeof(RawTextInputEventArgs), delegate(ParameterInfo[] wanted)
            {
                if (wanted.Length != 4 || wanted[3].ParameterType != typeof(string)) return null;
                return new object[] { Keyboard(), (ulong)Environment.TickCount64, top, text };
            });
        }

        /// <summary>Le centre du contrôle dans sa fenêtre, s'il y est ATTEIGNABLE : visible, et rien par-dessus.</summary>
        public static bool Reachable(Control target, out TopLevel top, out Point centre)
        {
            centre = new Point();
            top = target == null ? null : TopLevel.GetTopLevel(target);
            if (top == null || !target.IsEffectivelyVisible || !target.IsEffectivelyEnabled) return false;
            var translated = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), top);
            if (translated == null) return false;
            centre = translated.Value;
            var hit = top.InputHitTest(centre) as Visual;
            return hit != null && (ReferenceEquals(hit, target) || target.IsVisualAncestorOf(hit));
        }

        /// <summary>Un clic gauche au centre du contrôle. Faux s'il n'est pas atteignable.</summary>
        public static bool Click(Control target)
        {
            TopLevel top;
            Point centre;
            if (!Reachable(target, out top, out centre)) return false;
            if (Headless(top))
            {
                Avalonia.Headless.HeadlessWindowExtensions.MouseMove(top, centre, RawInputModifiers.None);
                Avalonia.Headless.HeadlessWindowExtensions.MouseDown(top, centre, MouseButton.Left, RawInputModifiers.None);
                Avalonia.Headless.HeadlessWindowExtensions.MouseUp(top, centre, MouseButton.Left, RawInputModifiers.None);
                return true;
            }
            return RawPointer(top, RawPointerEventType.Move, centre, RawInputModifiers.None)
                && RawPointer(top, RawPointerEventType.LeftButtonDown, centre, RawInputModifiers.LeftMouseButton)
                && RawPointer(top, RawPointerEventType.LeftButtonUp, centre, RawInputModifiers.None);
        }

        /// <summary>Une touche pressée puis relâchée, dans cette fenêtre.</summary>
        public static bool Press(TopLevel top, Key key, RawInputModifiers modifiers)
        {
            if (top == null) return false;
            if (Headless(top))
            {
                Avalonia.Headless.HeadlessWindowExtensions.KeyPress(top, key, modifiers);
                // Une fenêtre fermée par la touche ne reçoit plus son relâchement.
                if (top.PlatformImpl != null) Avalonia.Headless.HeadlessWindowExtensions.KeyRelease(top, key, modifiers);
                return true;
            }
            var down = RawKey(top, RawKeyEventType.KeyDown, key, modifiers);
            if (top.PlatformImpl != null) RawKey(top, RawKeyEventType.KeyUp, key, modifiers);
            return down;
        }

        /// <summary>Un texte tapé au clavier, dans cette fenêtre : il va au contrôle qui a le focus.</summary>
        public static bool Type(TopLevel top, string text)
        {
            if (top == null || string.IsNullOrEmpty(text)) return false;
            if (Headless(top)) { Avalonia.Headless.HeadlessWindowExtensions.KeyTextInput(top, text); return true; }
            return RawText(top, text);
        }
    }
}
