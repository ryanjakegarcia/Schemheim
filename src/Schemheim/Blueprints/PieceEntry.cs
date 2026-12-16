using System;
using System.Globalization;
using UnityEngine;

namespace PlanBuild.Blueprints
{
    public class PieceEntry
    {
        public string line;
        public string name;
        public string category;
        public float posX;
        public float posY;
        public float posZ;
        public float rotX;
        public float rotY;
        public float rotZ;
        public float rotW;
        public string additionalInfo;
        public float scaleX;
        public float scaleY;
        public float scaleZ;

        // name;category;posX;posY;posZ;rotX;rotY;rotZ;rotW[;info[;scaleX;scaleY;scaleZ[;data;chance]]]
        // Version 1 lines end after info, version 2 adds the scale. Infinity Hammer and Expand World add
        // object data and a spawn chance after the scale; those are ignored. Missing scale fields read as 1.
        public static PieceEntry FromBlueprint(string line)
        {
            var parts = line.Split(';');
            if (parts.Length < 9)
            {
                throw new FormatException($"Expected at least 9 fields separated by ';' (name;category;position;rotation), found {parts.Length}.");
            }
            string name = parts[0].Trim();
            string category = parts[1].Trim();
            Vector3 pos = new Vector3(Number(parts, 2, 0f), Number(parts, 3, 0f), Number(parts, 4, 0f));
            Quaternion rot = new Quaternion(Number(parts, 5, 0f), Number(parts, 6, 0f), Number(parts, 7, 0f), Number(parts, 8, 0f)).normalized;
            // Free text: commas here are not decimal commas.
            string additionalInfo = parts.Length > 9 ? parts[9] : null;
            if (string.IsNullOrEmpty(additionalInfo) || additionalInfo.Equals("\"\""))
            {
                additionalInfo = null;
            }
            else
            {
                try
                {
                    additionalInfo = SimpleJson.SimpleJson.DeserializeObject<string>(additionalInfo);
                }
                // Older blueprints store plain text, numbers or objects here; keep those as written.
                catch (Exception ex) when (ex is System.Runtime.Serialization.SerializationException || ex is InvalidCastException ||
                    ex is MissingMethodException || ex is FormatException || ex is OverflowException || ex is ArgumentException)
                {
                    additionalInfo = parts[9];
                }
            }
            Vector3 scale = new Vector3(Number(parts, 10, 1f), Number(parts, 11, 1f), Number(parts, 12, 1f));
            return new PieceEntry(name, category, pos, rot, additionalInfo, scale);
        }

        // BuildShare: name rotX rotY rotZ rotW posX posY posZ, separated by single spaces; an empty field
        // reads as 0. Infinity Hammer and Expand World add object data and a spawn chance; those are ignored.
        public static PieceEntry FromVBuild(string line)
        {
            var parts = line.Split(' ');
            if (parts.Length < 8)
            {
                throw new FormatException($"Expected at least 8 fields separated by spaces (name, rotation, position), found {parts.Length}.");
            }
            string name = parts[0];
            // PlanBuild lines separate fields with ';', so such a name could not be saved or restored.
            if (name.IndexOf(';') >= 0)
            {
                throw new FormatException($"Piece name '{name}' contains ';', which no Valheim piece name has.");
            }
            Quaternion rot = new Quaternion(Number(parts, 1, 0f), Number(parts, 2, 0f), Number(parts, 3, 0f), Number(parts, 4, 0f)).normalized;
            Vector3 pos = new Vector3(Number(parts, 5, 0f), Number(parts, 6, 0f), Number(parts, 7, 0f));
            string category = "Building";
            string additionalInfo = string.Empty;
            return new PieceEntry(name, category, pos, rot, additionalInfo, Vector3.one);
        }

        // A number field in invariant notation. Files saved by old versions under a comma-decimal culture
        // hold "1,5" for 1.5, so a comma reads as the decimal point. An empty or missing field is the fallback.
        private static float Number(string[] parts, int index, float fallback)
        {
            if (index >= parts.Length) return fallback;
            string text = parts[index].Trim();
            if (text.Length == 0) return fallback;
            if (!float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            {
                throw new FormatException($"'{text}' in field {index + 1} is not a number.");
            }
            return value;
        }

        public PieceEntry(string name, string category, Vector3 pos, Quaternion rot, string additionalInfo, Vector3 scale)
        {
            this.name = name.Split('(')[0];
            this.category = category;
            posX = pos.x;
            posY = pos.y;
            posZ = pos.z;
            rotX = rot.x;
            rotY = rot.y;
            rotZ = rot.z;
            rotW = rot.w;
            this.additionalInfo = additionalInfo;
            if (!string.IsNullOrEmpty(this.additionalInfo))
            {
                this.additionalInfo = string.Concat(this.additionalInfo.Split(';'));
            }
            scaleX = scale.x;
            scaleY = scale.y;
            scaleZ = scale.z;

            line = string.Join(";",
                this.name, this.category,
                InvariantString(posX), InvariantString(posY), InvariantString(posZ),
                InvariantString(rotX), InvariantString(rotY), InvariantString(rotZ), InvariantString(rotW),
                SimpleJson.SimpleJson.SerializeObject(this.additionalInfo),
                InvariantString(scaleX), InvariantString(scaleY), InvariantString(scaleZ));
        }

        public Vector3 GetPosition()
        {
            return new Vector3(posX, posY, posZ);
        }

        public Quaternion GetRotation()
        {
            return new Quaternion(rotX, rotY, rotZ, rotW);
        }

        public Vector3 GetScale()
        {
            return new Vector3(scaleX, scaleY, scaleZ);
        }

        internal static string InvariantString(float f)
        {
            return f.ToString(NumberFormatInfo.InvariantInfo);
        }
    }
}
