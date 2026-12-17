using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Hilfe in der App: die Anleitung für Anwender und das Testdrehbuch — zum Lesen auf der Seite
/// „Hilfe“ und zum Herunterladen als Markdown-Datei (z. B. um sie in eine KI einzulesen). Die Texte
/// werden mit der Anwendung ausgeliefert (eingebettet aus ANLEITUNG-ANWENDER.md und TESTDREHBUCH.md),
/// stehen also immer auf dem Stand des Programms. Lesen darf jeder angemeldete Mitarbeiter; die
/// Dokumente enthalten keine Preise und keine Kundendaten.
/// </summary>
[ApiController]
[Route("api/hilfe")]
[Authorize]
public class HilfeController : ControllerBase
{
    private static readonly HilfeDokument[] Dokumente =
    [
        new("anleitung", "Anleitung", "Wie man mit der Kundenzentrale arbeitet — nach Bereichen.", "Kundenzentrale-Anleitung.md"),
        new("testdrehbuch", "Testdrehbuch", "Schritt für Schritt durch ganze Abläufe — zum Durchspielen im Testsystem.", "Kundenzentrale-Testdrehbuch.md"),
    ];

    [HttpGet]
    public ActionResult<IReadOnlyList<HilfeDokument>> Liste() => Ok(Dokumente);

    [HttpGet("{schluessel}")]
    public ActionResult<HilfeInhalt> Inhalt(string schluessel) =>
        Dokumente.FirstOrDefault(d => d.Schluessel == schluessel) is { } dokument && Lesen(dokument) is { } text
            ? Ok(new HilfeInhalt(dokument, text))
            : NotFound();

    /// <summary>Das Dokument als Markdown-Datei zum Herunterladen.</summary>
    [HttpGet("{schluessel}/datei")]
    public IActionResult Datei(string schluessel) =>
        Dokumente.FirstOrDefault(d => d.Schluessel == schluessel) is { } dokument && Lesen(dokument) is { } text
            ? File(System.Text.Encoding.UTF8.GetBytes(text), "text/markdown; charset=utf-8", dokument.Dateiname)
            : NotFound();

    private static string? Lesen(HilfeDokument dokument)
    {
        using var strom = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Hilfe.{dokument.Schluessel}.md");
        if (strom is null)
            return null;
        using var leser = new StreamReader(strom, System.Text.Encoding.UTF8);
        return leser.ReadToEnd();
    }
}
