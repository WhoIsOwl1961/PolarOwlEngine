using System;
using Engine.Graphics;
using EngineColor = Engine.Graphics.Color;
using EngineTexture = Engine.Graphics.Texture;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine;

/// <summary>
/// Рисование спрайтов в мире Unity (Y вверх, единицы) через SpriteBatch движка:
/// кусок атласа и 9-slice с поворотом, масштабом и отражением.
/// </summary>
public static class SpriteBatchExtensions
{
    /// <summary>
    /// 9-slice в мире: кадр source из атласа (пиксели, сверху вниз) с рамкой border
    /// (x — слева, y — снизу, z — справа, w — сверху, пиксели) растягивается на прямоугольник
    /// localMin..localMin+localSize (единицы Unity, от точки объекта). Углы — border / pixelsPerUnit единиц
    /// и не растягиваются; если прямоугольник меньше рамки, углы уменьшаются.
    /// position, rotation (радианы, против часовой) и scale — Transform объекта в мире.
    /// </summary>
    public static void DrawNineSlice(this SpriteBatch batch, EngineTexture texture, Engine.RectInt source, Vector4 border,
        float pixelsPerUnit, NVector2 position, float rotation, NVector2 scale, NVector2 localMin, NVector2 localSize,
        EngineColor color)
    {
        if (localSize.X <= 0f || localSize.Y <= 0f || pixelsPerUnit <= 0f)
            return;

        int left = Math.Clamp((int)MathF.Round(border.x), 0, source.Width);
        int right = Math.Clamp((int)MathF.Round(border.z), 0, source.Width - left);
        int bottom = Math.Clamp((int)MathF.Round(border.y), 0, source.Height);
        int top = Math.Clamp((int)MathF.Round(border.w), 0, source.Height - bottom);

        // Углы в единицах мира; не больше, чем помещается.
        float leftUnits = left / pixelsPerUnit, rightUnits = right / pixelsPerUnit;
        float bottomUnits = bottom / pixelsPerUnit, topUnits = top / pixelsPerUnit;
        if (leftUnits + rightUnits > localSize.X)
        {
            float k = localSize.X / (leftUnits + rightUnits);
            leftUnits *= k;
            rightUnits *= k;
        }
        if (bottomUnits + topUnits > localSize.Y)
        {
            float k = localSize.Y / (bottomUnits + topUnits);
            bottomUnits *= k;
            topUnits *= k;
        }

        // Колонки (слева направо) и строки (сверху вниз): где на экране и какой кусок атласа.
        Span<float> columnX = stackalloc float[] { localMin.X, localMin.X + leftUnits, localMin.X + localSize.X - rightUnits };
        Span<float> columnW = stackalloc float[] { leftUnits, localSize.X - leftUnits - rightUnits, rightUnits };
        Span<int> sourceX = stackalloc int[] { source.X, source.X + left, source.Right - right };
        Span<int> sourceW = stackalloc int[] { left, source.Width - left - right, right };

        float topY = localMin.Y + localSize.Y;
        Span<float> rowTop = stackalloc float[] { topY, topY - topUnits, localMin.Y + bottomUnits };
        Span<float> rowH = stackalloc float[] { topUnits, localSize.Y - topUnits - bottomUnits, bottomUnits };
        Span<int> sourceY = stackalloc int[] { source.Y, source.Y + top, source.Bottom - bottom };
        Span<int> sourceH = stackalloc int[] { top, source.Height - top - bottom, bottom };

        for (int row = 0; row < 3; row++)
        {
            if (rowH[row] <= 0f || sourceH[row] <= 0)
                continue;
            for (int column = 0; column < 3; column++)
            {
                if (columnW[column] <= 0f || sourceW[column] <= 0)
                    continue;
                batch.DrawSpritePiece(texture, new Engine.RectInt(sourceX[column], sourceY[row], sourceW[column], sourceH[row]),
                    columnX[column], rowTop[row], columnW[column], rowH[row], position, rotation, scale, color);
            }
        }
    }

    /// <summary>
    /// Кусок атласа source, растянутый на прямоугольник объекта: левый верхний угол (left, top) и размер
    /// (width, height) — в единицах Unity в своих координатах объекта (Y вверх).
    /// </summary>
    public static void DrawSpritePiece(this SpriteBatch batch, EngineTexture texture, Engine.RectInt source,
        float left, float top, float width, float height, NVector2 position, float rotation, NVector2 scale, EngineColor color)
    {
        if (source.Width <= 0 || source.Height <= 0 || width <= 0f || height <= 0f)
            return;
        // Единиц на пиксель кадра. Origin в пикселях кадра подобран так, чтобы левый верхний угол куска
        // встал в (left, top) объекта; минус по Y — потому что в мире Unity Y вверх, а строки текстуры идут вниз.
        float unitsPerPixelX = width / source.Width;
        float unitsPerPixelY = height / source.Height;
        var origin = new NVector2(-left / unitsPerPixelX, top / unitsPerPixelY);
        var drawScale = new NVector2(unitsPerPixelX * scale.X, -unitsPerPixelY * scale.Y);
        batch.Draw(texture, position, source, color, rotation, origin, drawScale);
    }
}
