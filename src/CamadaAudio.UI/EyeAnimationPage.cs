using System.IO;
using System.Reflection;

namespace CamadaAudio.UI;

/// <summary>Monta o HTML da animação ASCII do canto a partir dos recursos
/// embutidos (index.html + style.css + script.js), sem depender de arquivos
/// soltos no disco — funciona também no publish single-file.</summary>
internal static class EyeAnimationPage
{
    public static string Build()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var html = Read(assembly, "index.html");
        var css = Read(assembly, "style.css");
        var js = Read(assembly, "script.js");

        html = html.Replace("<link rel=\"stylesheet\" href=\"style.css\">", $"<style>{css}</style>");
        html = html.Replace("<script src=\"script.js\"></script>", $"<script>{js}</script>");
        html = html.Replace("</head>",
            "<style>html,body{background:transparent}.hint{display:none}</style></head>");
        return html;
    }

    private static string Read(Assembly assembly, string file)
    {
        var suffix = ".EyeAnimation." + file;
        var name = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"recurso embutido não encontrado: *{suffix}");
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"stream nulo: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
