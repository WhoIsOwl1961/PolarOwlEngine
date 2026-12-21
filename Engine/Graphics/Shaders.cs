namespace Engine.Graphics;

/// <summary>
/// Шейдеры рендера спрайтов (GLSL 4.10 core, как в примерах BRUTAL).
/// Позиции приходят уже в clip space: камеру и поворот считает процессор в SpriteBatch.
/// </summary>
internal static class Shaders
{
    public static ReadOnlySpan<byte> SpriteVertex => """
        #version 410 core
        layout(location = 0) in vec2 aPosition;
        layout(location = 1) in vec2 dx;
        layout(location = 2) in vec2 dy;
        layout(location = 3) in vec4 uv;
        layout(location = 4) in vec4 aColor;

        out vec2 vUv;
        out vec4 vColor;

        void main()
        {
            vec2 corner = vec2(gl_VertexID == 1 || gl_VertexID == 2, gl_VertexID >= 2);
            vUv = mix(uv.xy,uv.zw,corner);
            vColor = aColor;
            gl_Position = vec4(aPosition + dx*corner.x + dy*corner.y, 0.0, 1.0);
        }
        """u8;

    public static ReadOnlySpan<byte> SpriteFragment => """
        #version 410 core
        in vec2 vUv;
        in vec4 vColor;

        uniform sampler2D uTexture;

        out vec4 fragColor;

        void main()
        {
            fragColor = texture(uTexture, vUv) * vColor;
        }
        """u8;
}
