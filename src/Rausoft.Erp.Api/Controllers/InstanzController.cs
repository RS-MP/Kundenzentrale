using Microsoft.AspNetCore.Mvc;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>Kennzeichnung der Instanz fürs Frontend (Band „Testsystem") und der eingespielte Programmstand.</summary>
[ApiController]
[Route("api/instanz")]
public class InstanzController(InstanzOptionen instanz, IWebHostEnvironment umgebung) : ControllerBase
{
    // Die Datei ändert sich nur mit dem Einspielen — und das startet die Anwendung neu: einmal lesen genügt
    private static string? _stand;
    private static bool _standGelesen;

    [HttpGet]
    public ActionResult<InstanzInfo> Info()
    {
        if (!_standGelesen)
        {
            _stand = StandLesen(umgebung.ContentRootPath);
            _standGelesen = true;
        }
        return Ok(new InstanzInfo(
            instanz.Testsystem,
            instanz.Testsystem && string.IsNullOrWhiteSpace(instanz.Bezeichnung) ? "Testsystem" : instanz.Bezeichnung.Trim(),
            _stand));
    }

    /// <summary>Erste Zeile der <c>stand.txt</c>, die <c>veroeffentlichen.ps1</c> neben die Anwendung legt (Commit und Bauzeit).</summary>
    private static string? StandLesen(string ordner)
    {
        try
        {
            var datei = Path.Combine(ordner, "stand.txt");
            if (!System.IO.File.Exists(datei))
                return null;
            var zeile = System.IO.File.ReadLines(datei).FirstOrDefault()?.Trim();
            return string.IsNullOrEmpty(zeile) ? null : zeile.Length > 200 ? zeile[..200] : zeile;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
