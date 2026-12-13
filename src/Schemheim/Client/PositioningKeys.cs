using System;
using System.Linq;
using UnityEngine;

namespace PlanBuild.Client
{
    // The keys held with the mouse wheel to move and turn the hologram. A left-side modifier also
    // accepts its right-side twin, so the default Ctrl/Alt/Shift work from either side of the keyboard.
    internal readonly struct PositioningKeys
    {
        public static readonly PositioningKeys Default =
            new PositioningKeys(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.X, KeyCode.LeftShift);

        public KeyCode Move { get; }
        public KeyCode Height { get; }
        public KeyCode Sideways { get; }
        public KeyCode Coarse { get; }

        public PositioningKeys(KeyCode move, KeyCode height, KeyCode sideways, KeyCode coarse)
        {
            Move = move;
            Height = height;
            Sideways = sideways;
            Coarse = coarse;
        }

        // Every key set, and no two the same once left and right twins count as one key.
        public bool Valid
        {
            get
            {
                var keys = new[] { Move, Height, Sideways, Coarse };
                return keys.All(key => key != KeyCode.None) && keys.Select(Canonical).Distinct().Count() == keys.Length;
            }
        }

        public PositioningKeys OrDefault() => Valid ? this : Default;

        public string Hints
        {
            get
            {
                string move = Name(Move), height = Name(Height);
                return $"{move} + wheel: forward/back   |   {move} + {Name(Sideways)} + wheel: sideways\n" +
                    $"{height} + wheel: height   |   {move} + {height} + wheel: rotate   |   {Name(Coarse)}: larger steps";
            }
        }

        public string CaptureHints
        {
            get
            {
                string move = Name(Move);
                return "Left click: corner A | Right click: corner B | Middle click: switch corner\n" +
                    $"{move} + wheel: forward/back | {move} + {Name(Sideways)} + wheel: sideways | {Name(Height)} + wheel: height | {Name(Coarse)}: 1 m";
            }
        }

        public static bool Held(KeyCode key, Func<KeyCode, bool> pressed)
        {
            if (key == KeyCode.None) return false;
            if (pressed(key)) return true;
            var twin = Twin(key);
            return twin != KeyCode.None && pressed(twin);
        }

        public static KeyCode Twin(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.LeftControl: return KeyCode.RightControl;
                case KeyCode.RightControl: return KeyCode.LeftControl;
                case KeyCode.LeftAlt: return KeyCode.RightAlt;
                case KeyCode.RightAlt: return KeyCode.LeftAlt;
                case KeyCode.LeftShift: return KeyCode.RightShift;
                case KeyCode.RightShift: return KeyCode.LeftShift;
                case KeyCode.LeftCommand: return KeyCode.RightCommand;
                case KeyCode.RightCommand: return KeyCode.LeftCommand;
                default: return KeyCode.None;
            }
        }

        public static string Name(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.LeftControl:
                case KeyCode.RightControl: return "Ctrl";
                case KeyCode.LeftAlt:
                case KeyCode.RightAlt: return "Alt";
                case KeyCode.LeftShift:
                case KeyCode.RightShift: return "Shift";
                case KeyCode.LeftCommand:
                case KeyCode.RightCommand: return "Cmd";
                default: return key.ToString();
            }
        }

        private static KeyCode Canonical(KeyCode key)
        {
            var twin = Twin(key);
            return twin != KeyCode.None && twin < key ? twin : key;
        }
    }
}
