namespace ChessFixer.Client.Services;

/// <summary>
/// The version of ChessFixer and what changed per version, shown on the 'Over' tab of the configuration. Add a new
/// version at the top of <see cref="Changes"/> (and update <see cref="Current"/>) with every release. The texts are
/// Dutch: they are shown as they are.
/// </summary>
public static class AppVersion
{
    public const string Current = "0.8";

    public sealed record Release(string Version, DateOnly Date, IReadOnlyList<string> Changes);

    /// <summary>Newest first.</summary>
    public static readonly IReadOnlyList<Release> Changes =
    [
        new("0.8", new DateOnly(2026, 12, 11),
        [
            "Een toernooi kan worden afgebroken: het wordt verwijderd met alle rondes en gespeelde partijen (bevestigen door 'ja ik weet het zeker' te typen).",
            "Uitslagen van eerdere rondes kunnen worden gecorrigeerd, zolang het toernooi niet is afgesloten.",
            "Bij een competitie krijgt een speler die al zijn partijen heeft gespeeld de status 'Alle partijen gespeeld' in plaats van 'Wacht op volgende ronde'.",
            "Spelers-tab van een toernooi: de kolom 'Doet mee' heet nu 'Aanwezig'.",
            "Inhaalpartij invoeren: alleen nog 1-0, remise en 0-1 (geen reglementaire uitslagen).",
            "Ratingpagina: de kolom 'Verwerkte partijen' en de knop naar het ratinglogboek zijn weg; het logboek heeft geen knop meer naar de ratingpagina (beide staan in het hoofdmenu).",
            "Analyse aanmaken door na te spelen op het digitale bord: alleen de laatste zet kan worden aangepast; een eerdere zet wijzigen kan na het verwijderen van de zetten erna (knop 'Laatste zet verwijderen'). Bij een foto van het notatieformulier kan elke zet nog steeds worden aangepast.",
            "De terugknop van 'Analyse aanmaken' vanuit de spelerslade gaat terug naar die speler in de lade.",
            "Rondes-tab: bij een partij met zetten opent de knop de analyse in plaats van het opnieuw invoeren van de zetten.",
            "Nieuw tabblad 'Over' onder Configuratie, met de versie en deze lijst met wijzigingen."
        ])
    ];
}
