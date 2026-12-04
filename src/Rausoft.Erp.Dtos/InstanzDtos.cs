namespace Rausoft.Erp.Dtos;

/// <summary>Kennzeichnung der Instanz: im Testsystem zeigt das Frontend ein deutliches Band.</summary>
/// <param name="Stand">Eingespielter Programmstand (Commit und Bauzeit aus <c>stand.txt</c>); leer, wenn nicht über das Veröffentlichen-Skript eingespielt.</param>
public record InstanzInfo(bool Testsystem, string Bezeichnung, string? Stand = null);
