using System;

namespace Project.CharacterCreator
{
    /// <summary>
    /// Plain data only. No scene objects, renderers, materials or prefab references are serialized.
    /// This keeps the appearance file independent from a particular scene.
    /// </summary>
    [Serializable]
    public sealed class CharacterAppearanceData
    {
        public int version = 1;
        public PartSelection[] parts = new PartSelection[0];
        public BlendShapeValue[] blendShapes = new BlendShapeValue[0];
        public ColorValue[] colors = new ColorValue[0];

        [Serializable]
        public struct PartSelection
        {
            public string slotId;
            public string optionId;
        }

        [Serializable]
        public struct BlendShapeValue
        {
            public string id;
            public float value;
        }

        [Serializable]
        public struct ColorValue
        {
            public string id;
            public float r;
            public float g;
            public float b;
            public float a;

            public UnityEngine.Color ToColor()
            {
                return new UnityEngine.Color(r, g, b, a);
            }

            public static ColorValue FromColor(string id, UnityEngine.Color color)
            {
                return new ColorValue
                {
                    id = id,
                    r = color.r,
                    g = color.g,
                    b = color.b,
                    a = color.a
                };
            }
        }
    }
}
