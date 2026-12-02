using Microsoft.AspNetCore.Mvc;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Ansprechpartner eines Kunden anlegen und ändern (Fenster in der Kundenakte). Jeder angemeldete
/// Mitarbeiter darf das (Entscheidung MP 30.11.2026); jede Änderung steht im Verlauf der Akte.
/// Einen Lösch-Endpunkt gibt es bewusst nicht — Ansprechpartner werden auf inaktiv gesetzt.
/// </summary>
[ApiController]
[Route("api/kunden/{kundeId:int}/ansprechpartner")]
public class AnsprechpartnerController(AnsprechpartnerDienst dienst, AngemeldeterMitarbeiter angemeldet) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<AnsprechpartnerErgebnis>> Anlegen(int kundeId, AnsprechpartnerEingabe eingabe, CancellationToken ct) =>
        Antwort(await dienst.AnlegenAsync(kundeId, eingabe, await angemeldet.IdAsync(ct), ct));

    /// <summary>Ändern — auch „auf inaktiv setzen“ (Feld <c>Aktiv</c>).</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<AnsprechpartnerErgebnis>> Aendern(int kundeId, int id, AnsprechpartnerEingabe eingabe, CancellationToken ct) =>
        Antwort(await dienst.AendernAsync(kundeId, id, eingabe, await angemeldet.IdAsync(ct), ct));

    /// <summary>Eine hier gemachte Änderung bzw. Neuanlage (erneut) nach Odoo übertragen.</summary>
    [HttpPost("{id:int}/odoo")]
    public async Task<ActionResult<AnsprechpartnerErgebnis>> NachOdoo(int kundeId, int id, CancellationToken ct) =>
        Antwort(await dienst.UebertragenAsync(kundeId, id, ct));

    private ActionResult<AnsprechpartnerErgebnis> Antwort(AnsprechpartnerDienst.Antwort antwort) =>
        antwort.Ergebnis is { } ergebnis ? Ok(ergebnis) : StatusCode(antwort.Status, antwort.Fehler);
}
