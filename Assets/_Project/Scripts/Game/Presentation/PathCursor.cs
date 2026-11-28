using UnityEngine;

namespace HeroTown.Game
{
    /// <summary>A mouse cursor of three paving stones, shown while path mode is on so it's obvious.</summary>
    public static class PathCursor
    {
        static Texture2D texture;

        public static void Show(bool on)
        {
            if (on) Cursor.SetCursor(Texture, new Vector2(3, 3), CursorMode.Auto);
            else Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        }

        static Texture2D Texture => texture != null ? texture : texture = Draw();

        /// <summary>Draws the cursor in code: an arrow tip with three flat stones trailing behind it.</summary>
        static Texture2D Draw()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var clear = new Color(0, 0, 0, 0);
            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

            void Set(int x, int y, Color c)
            {
                if (x < 0 || y < 0 || x >= size || y >= size) return;
                pixels[(size - 1 - y) * size + x] = c; // y measured from the top
            }

            // A small arrow tip at the hotspot (top-left) so pointing still feels precise.
            var outline = new Color(0.2f, 0.12f, 0.05f, 1f);
            var fill = new Color(1f, 0.92f, 0.7f, 1f);
            for (int y = 0; y < 11; y++)
                for (int x = 0; x <= y / 2 + 1 && x < 7; x++)
                    Set(x + 1, y + 1, x == 0 || x == y / 2 + 1 || y == 10 ? outline : fill);

            // Three oval paving stones going down and to the right.
            var stone = new Color(0.82f, 0.74f, 0.58f, 1f);
            var edge = new Color(0.35f, 0.25f, 0.15f, 1f);
            foreach (var (cx, cy) in new[] { (13, 12), (20, 19), (27, 26) })
            {
                for (int y = -5; y <= 5; y++)
                    for (int x = -6; x <= 6; x++)
                    {
                        float d = (x * x) / 36f + (y * y) / 16f;
                        if (d <= 1f) Set(cx + x, cy + y, d > 0.65f ? edge : stone);
                    }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }
    }
}
