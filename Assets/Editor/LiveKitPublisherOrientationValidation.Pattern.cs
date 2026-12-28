using UnityEngine;

public static partial class LiveKitPublisherOrientationValidation
{
    private static Texture2D CreatePattern()
    {
        var texture = new Texture2D(256, 144, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Point;
        for (int y = 0; y < texture.height; y++)
            for (int x = 0; x < texture.width; x++)
                texture.SetPixel(x, y, y >= 72 ? (x < 128 ? Color.red : Color.green) :
                    (x < 128 ? Color.blue : Color.yellow));
        DrawWord(texture, "TOP", 126);
        DrawWord(texture, "BOTTOM", 8);
        texture.Apply();
        return texture;
    }

    private static void DrawWord(Texture2D texture, string word, int y)
    {
        int start = (texture.width - word.Length * 8) / 2;
        for (int py = y - 2; py < y + 12; py++)
            for (int x = start - 3; x < start + word.Length * 8 + 1; x++) texture.SetPixel(x, py, Color.black);
        for (int i = 0; i < word.Length; i++)
        {
            string glyph = word[i] switch {
                'T' => "111010010010010", 'O' => "111101101101111", 'P' => "110101110100100",
                'B' => "110101110101110", 'M' => "101111111101101", _ => "000000000000000"
            };
            for (int row = 0; row < 5; row++)
                for (int col = 0; col < 3; col++)
                    if (glyph[row * 3 + col] == '1')
                        for (int dy = 0; dy < 2; dy++)
                            for (int dx = 0; dx < 2; dx++)
                                texture.SetPixel(start + i * 8 + col * 2 + dx, y + (4 - row) * 2 + dy, Color.white);
        }
    }
}
