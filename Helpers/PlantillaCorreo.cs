using System.Net;
using System.Text;

namespace MecaniCar360.Helpers;

// Plantilla institucional única de los correos de MecaniCar360 (HTML adaptable + alternativa en texto plano).
// Todos los textos se reciben en texto plano y se codifican aquí; ningún llamador arma HTML propio.
public static class PlantillaCorreo
{
    public sealed record Mensaje(string Html, string Texto);
    public sealed record Boton(string Texto, string Url);

    private const string Marino = "#14233d", Azul = "#1d5bd6", Fondo = "#f4f5f8", Borde = "#dfe3ea";

    public static Mensaje Construir(string titulo, string? nombre, IEnumerable<string> parrafos, Boton? boton = null,
        string? destacado = null, string? vencimiento = null, IEnumerable<string>? avisos = null)
    {
        var ps = parrafos.ToList();
        var av = (avisos ?? []).ToList();
        string E(string? t) => WebUtility.HtmlEncode(t ?? "");
        var saludo = string.IsNullOrWhiteSpace(nombre) ? "Hola," : $"Hola, {nombre.Trim()}:";

        var h = new StringBuilder();
        h.Append("<!DOCTYPE html><html lang=\"es-AR\"><head><meta charset=\"utf-8\">")
         .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
         .Append("<title>").Append(E(titulo)).Append("</title>")
         .Append("<style>@media only screen and (max-width:620px){.mc-caja{width:100%!important;border-radius:0!important}")
         .Append(".mc-pad{padding:20px!important}.mc-boton a{display:block!important}}</style></head>")
         .Append($"<body style=\"margin:0;padding:0;background:{Fondo};font-family:Segoe UI,Arial,sans-serif;color:#1f2937\">")
         .Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:{Fondo}\"><tr><td align=\"center\" style=\"padding:24px 12px\">")
         .Append($"<table role=\"presentation\" class=\"mc-caja\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" style=\"width:600px;max-width:100%;background:#ffffff;border:1px solid {Borde};border-radius:10px;overflow:hidden\">")
         .Append($"<tr><td style=\"background:{Marino};padding:18px 28px;color:#ffffff;font-size:20px;font-weight:600;letter-spacing:.3px\">MecaniCar360")
         .Append("<div style=\"font-size:12px;font-weight:400;color:#c7d2e5;margin-top:2px\">Gestión integral de su taller</div></td></tr>")
         .Append("<tr><td class=\"mc-pad\" style=\"padding:28px\">")
         .Append($"<h1 style=\"margin:0 0 16px;font-size:22px;line-height:1.3;color:{Marino}\">").Append(E(titulo)).Append("</h1>")
         .Append("<p style=\"margin:0 0 14px;font-size:16px;line-height:1.5\">").Append(E(saludo)).Append("</p>");
        foreach (var p in ps) h.Append("<p style=\"margin:0 0 14px;font-size:16px;line-height:1.5\">").Append(E(p)).Append("</p>");
        if (!string.IsNullOrWhiteSpace(destacado))
            h.Append($"<p style=\"margin:0 0 18px;padding:12px 14px;background:{Fondo};border:1px solid {Borde};border-radius:6px;font-family:Consolas,monospace;font-size:15px;word-break:break-all\">")
             .Append("<code>").Append(E(destacado)).Append("</code></p>");
        if (boton != null)
            h.Append("<table role=\"presentation\" class=\"mc-boton\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:8px 0 18px\"><tr><td>")
             .Append($"<a href=\"{E(boton.Url)}\" style=\"display:inline-block;background:{Azul};color:#ffffff;text-decoration:none;font-weight:600;font-size:16px;padding:13px 26px;border-radius:6px;text-align:center\">")
             .Append(E(boton.Texto)).Append("</a></td></tr></table>")
             .Append("<p style=\"margin:0 0 14px;font-size:13px;line-height:1.5;color:#4b5563\">Si el botón no funciona, copie y pegue este enlace en su navegador:<br>")
             .Append($"<span style=\"word-break:break-all;color:{Azul}\">").Append(E(boton.Url)).Append("</span></p>");
        if (!string.IsNullOrWhiteSpace(vencimiento))
            h.Append("<p style=\"margin:0 0 14px;font-size:15px;line-height:1.5;padding:10px 14px;background:#fff7e6;border-left:4px solid #f59e0b\">")
             .Append(E(vencimiento)).Append("</p>");
        foreach (var a in av)
            h.Append("<p style=\"margin:0 0 10px;font-size:13px;line-height:1.5;color:#4b5563\">").Append(E(a)).Append("</p>");
        h.Append("</td></tr>")
         .Append($"<tr><td style=\"background:{Fondo};padding:16px 28px;font-size:12px;line-height:1.5;color:#6b7280;border-top:1px solid {Borde}\">")
         .Append("Este mensaje fue enviado automáticamente por MecaniCar360. No responda a este correo.<br>")
         .Append("Nunca le pediremos su contraseña por correo electrónico.</td></tr></table></td></tr></table></body></html>");

        var t = new StringBuilder();
        t.AppendLine("MecaniCar360").AppendLine(titulo).AppendLine().AppendLine(saludo).AppendLine();
        foreach (var p in ps) t.AppendLine(p).AppendLine();
        if (!string.IsNullOrWhiteSpace(destacado)) t.AppendLine(destacado).AppendLine();
        if (boton != null) t.AppendLine(boton.Texto + ":").AppendLine(boton.Url).AppendLine();
        if (!string.IsNullOrWhiteSpace(vencimiento)) t.AppendLine(vencimiento).AppendLine();
        foreach (var a in av) t.AppendLine(a);
        t.AppendLine().AppendLine("--").AppendLine("Mensaje automático de MecaniCar360. No responda a este correo.")
         .AppendLine("Nunca le pediremos su contraseña por correo electrónico.");
        return new Mensaje(h.ToString(), t.ToString());
    }
}
