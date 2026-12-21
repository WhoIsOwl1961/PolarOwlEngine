namespace UnityEngine;

/// <summary>Материал (шейдеров здесь нет — только для совместимости: material.color хранится, но не рисуется).</summary>
public class Material : Object
{
    private readonly System.Collections.Generic.Dictionary<string, float> _floats = new();

    public Material()
    {
    }

    public Material(Material source)
    {
        if (source is not null)
        {
            color = source.color;
            _floats = new(source._floats);
        }
    }

    public Color color { get; set; } = Color.white;

    public float GetFloat(string name) => _floats.TryGetValue(name, out float value) ? value : 0f;

    public void SetFloat(string name, float value)
    {
        _floats[name] = value;
    }

    public void SetColor(string name, Color value)
    {
        if (name is "_Color" or "_BaseColor")
            color = value;
    }

    public Color GetColor(string name) => color;
}
