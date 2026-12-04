namespace Rausoft.Erp.Web.Komponenten;

/// <summary>
/// Zahlen der linken Spalte der Kundenakte für die Sprungmarken der festen Leiste.
/// <paramref name="Stand"/> zählt mit jedem vollständigen Laden hoch (nicht bei einem bloßen
/// Filterwechsel im Verlauf) — dann lädt die Akte auch die „Lage“ neu.
/// </summary>
public sealed record AkteZahlen(int Offen, int Ueberfaellig, int Verlauf, int Stand);
