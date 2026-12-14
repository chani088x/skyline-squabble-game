using System.IO;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Paints the application icon: the pink monster's face on a rounded lilac tile. It is drawn in
    /// code like the rest of the game's art, so the icon needs no outside file. Story 030.
    /// </summary>
    public static class IconBuilder
    {
        const int Size = 1024;
        const float Soft = 1.5f;

        static readonly Color Ink = new Color32(0x3A, 0x2A, 0x44, 0xFF);
        static readonly Color TileTop = new Color32(0xC9, 0xB6, 0xFF, 0xFF);
        static readonly Color TileBottom = new Color32(0x8F, 0x7A, 0xD9, 0xFF);
        static readonly Color Body = new Color32(0xFF, 0x9E, 0xC4, 0xFF);
        static readonly Color BodyShade = new Color32(0xE8, 0x7A, 0xAC, 0xFF);
        static readonly Color Horn = new Color32(0xFF, 0xD6, 0x6B, 0xFF);
        static readonly Color Cheek = new Color32(0xFF, 0x7E, 0xA8, 0xFF);
        static readonly Color Building = new Color32(0xFF, 0xF8, 0xEC, 0xFF);
        static readonly Color Window = new Color32(0x5C, 0x86, 0xC8, 0xFF);

        /// <summary>Paints the icon, saves it as a PNG asset and returns the imported texture.</summary>
        public static Texture2D Build(string assetPath)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    pixels[(y * Size) + x] = Paint(new Vector2(x + 0.5f, y + 0.5f));
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(assetPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = Size;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        /// <summary>The colour of one point of the icon, with y measured up from the bottom.</summary>
        static Color Paint(Vector2 point)
        {
            Vector2 centre = new Vector2(Size * 0.5f, Size * 0.5f);

            // The tile: a rounded square, lighter at the top.
            float tile = RoundedBox(point - centre, new Vector2(Size * 0.47f, Size * 0.47f), Size * 0.2f);
            Color colour = Color.Lerp(TileBottom, TileTop, point.y / Size);
            float alpha = Cover(tile);

            // A little building held overhead, tilted.
            Vector2 held = Rotate(point - new Vector2(Size * 0.5f, Size * 0.83f), -12f);
            float building = RoundedBox(held, new Vector2(Size * 0.105f, Size * 0.085f), Size * 0.012f);
            colour = Over(colour, Ink, Cover(building - (Size * 0.014f)));
            colour = Over(colour, Building, Cover(building));
            for (int column = -1; column <= 1; column++)
            {
                for (int row = -1; row <= 0; row++)
                {
                    Vector2 pane = held - new Vector2(column * Size * 0.062f, (row * Size * 0.07f) + (Size * 0.035f));
                    colour = Over(colour, Window, Cover(RoundedBox(pane, new Vector2(Size * 0.019f, Size * 0.022f), Size * 0.004f)));
                }
            }

            // Horns, behind the body.
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 tip = new Vector2(centre.x + (side * Size * 0.2f), Size * 0.79f);
                Vector2 inner = new Vector2(centre.x + (side * Size * 0.09f), Size * 0.6f);
                Vector2 outer = new Vector2(centre.x + (side * Size * 0.27f), Size * 0.58f);
                float horn = Triangle(point, tip, inner, outer);
                colour = Over(colour, Ink, Cover(horn - (Size * 0.016f)));
                colour = Over(colour, Horn, Cover(horn));
            }

            // The body: a squashed ball with a darker underside.
            Vector2 bodyCentre = new Vector2(centre.x, Size * 0.4f);
            float body = Ellipse(point - bodyCentre, new Vector2(Size * 0.33f, Size * 0.29f));
            colour = Over(colour, Ink, Cover(body - (Size * 0.016f)));
            Color bodyColour = Color.Lerp(BodyShade, Body, Mathf.InverseLerp(Size * 0.16f, Size * 0.42f, point.y));
            colour = Over(colour, bodyColour, Cover(body));

            // A monster's face: round white eyes that look inwards, freckles, and a wide grin with two fangs.
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 eye = point - new Vector2(centre.x + (side * Size * 0.13f), Size * 0.47f);
                float white = Ellipse(eye, new Vector2(Size * 0.075f, Size * 0.075f));
                colour = Over(colour, Ink, Cover(white - (Size * 0.014f)));
                colour = Over(colour, Color.white, Cover(white));
                Vector2 pupil = eye + new Vector2(side * Size * 0.022f, Size * 0.012f);
                colour = Over(colour, Ink, Cover(Ellipse(pupil, new Vector2(Size * 0.034f, Size * 0.034f))));
                for (int freckle = 0; freckle < 3; freckle++)
                {
                    Vector2 spot = point - new Vector2(centre.x + (side * Size * (0.2f + (freckle * 0.03f))), Size * (0.35f - (freckle % 2 * 0.025f)));
                    colour = Over(colour, Cheek, Cover(Ellipse(spot, new Vector2(Size * 0.011f, Size * 0.011f))));
                }
            }

            Vector2 mouth = point - new Vector2(centre.x, Size * 0.33f);
            float grin = Mathf.Max(Ellipse(mouth, new Vector2(Size * 0.15f, Size * 0.1f)), mouth.y);
            colour = Over(colour, Ink, Cover(grin));
            foreach (float side in new[] { -1f, 1f })
            {
                // Fangs hang from the top of the grin and stay inside it.
                Vector2 root = new Vector2(centre.x + (side * Size * 0.07f), Size * 0.33f);
                float fang = Triangle(point, root + new Vector2(-Size * 0.03f, 0f), root + new Vector2(Size * 0.03f, 0f), root + new Vector2(0f, -Size * 0.06f));
                colour = Over(colour, Color.white, Mathf.Min(Cover(fang), Cover(grin + (Size * 0.006f))));
            }

            colour.a = alpha;
            return colour;
        }

        /// <summary>How much of a pixel a shape covers, from its signed distance: 1 inside, 0 outside, soft at the edge.</summary>
        static float Cover(float distance)
        {
            return Mathf.Clamp01(0.5f - (distance / Soft));
        }

        static Color Over(Color below, Color above, float amount)
        {
            return Color.Lerp(below, above, Mathf.Clamp01(amount));
        }

        static Vector2 Rotate(Vector2 point, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return new Vector2((point.x * cos) - (point.y * sin), (point.x * sin) + (point.y * cos));
        }

        static float RoundedBox(Vector2 point, Vector2 half, float radius)
        {
            Vector2 q = new Vector2(Mathf.Abs(point.x), Mathf.Abs(point.y)) - half + new Vector2(radius, radius);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
        }

        /// <summary>Near enough to a distance for an outline: exact on the axes, a little short elsewhere.</summary>
        static float Ellipse(Vector2 point, Vector2 radii)
        {
            float scaled = new Vector2(point.x / radii.x, point.y / radii.y).magnitude;
            return (scaled - 1f) * Mathf.Min(radii.x, radii.y);
        }

        static float Triangle(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
        {
            float winding = Mathf.Sign(Cross(b - a, c - a));
            float inside = Mathf.Max(Edge(point, a, b, winding), Mathf.Max(Edge(point, b, c, winding), Edge(point, c, a, winding)));
            return inside;
        }

        /// <summary>Distance outside one edge of a triangle; negative on the inner side.</summary>
        static float Edge(Vector2 point, Vector2 from, Vector2 to, float winding)
        {
            Vector2 along = (to - from).normalized;
            return -winding * Cross(along, point - from);
        }

        static float Cross(Vector2 a, Vector2 b)
        {
            return (a.x * b.y) - (a.y * b.x);
        }
    }
}
