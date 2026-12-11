namespace ChessFixer.Client.Services;

/// <summary>
/// The version of ChessFixer and what changed per version, shown on the 'Over' tab of the configuration. Add a new
/// version at the top of <see cref="Changes"/> (and update <see cref="Current"/>) with every release. The texts are
/// Dutch: they are shown as they are.
/// </summary>
public static class AppVersion
{
    public const string Current = "0.10";

    public sealed record Release(string Version, DateOnly Date, IReadOnlyList<string> Changes);

    /// <summary>Newest first.</summary>
    public static readonly IReadOnlyList<Release> Changes =
    [
        new("0.10", new DateOnly(2026, 12, 11),
        [
            "Het AI-verslag (van een ronde en van het toernooi) gebruikt de opmerkingen bij de partijen, ook die via de telefoon zijn toegevoegd, en vertelt partijen met zetten als verhaal: de opening, de keerpunten volgens Stockfish en het einde.",
            "Een verslag kan met één klik als concept-blogbericht naar de WordPress-website van de club, met de foto's van de partijen (de eerste als uitgelichte afbeelding, de rest tussen de alinea's en in een galerij). Er is geen plugin nodig.",
            "Nieuw tabblad 'WordPress' onder Configuratie: het adres van de website, de gebruiker en een applicatiewachtwoord.",
            "In het blogbericht staan de partijen met zetten als schaakbord (plugin RPB Chessboard), met de oordelen van Stockfish (?!, ?, ??) en de betere zet bij fouten. Het bord is meteen zichtbaar, boven de notatie.",
            "Het schaakbord en de foto's van een partij staan direct onder de alinea waarin die partij wordt besproken; partijen die niet genoemd worden staan onderaan."
        ]),
        new("0.9", new DateOnly(2026, 12, 11),
        [
            "Partijkaart: het knopje 'Analyse aanmaken' is een menu (…) geworden met 'Analyse aanmaken', 'Foto toevoegen' en 'Opmerking toevoegen'.",
            "Bij elke partij kunnen foto's worden bewaard (bijvoorbeeld voor een verslag op de website) en opmerkingen over gebeurtenissen tijdens de partij of eromheen. De kaart toont hoeveel er zijn.",
            "Op de partijkaart van een lopende of gespeelde ronde staat rechtsonder een QR-code. Met je telefoon gescand krijg je zonder in te loggen drie grote knoppen: 'Analyse maken' (via een foto van het notatieformulier, naspelen op het digitale bord of PGN plakken), 'Foto toevoegen' en 'Opmerking toevoegen'. Verwijderen kan alleen op de computer.",
            "Analyse aanmaken op de computer: de QR-code bij 'Foto van het notatieformulier' is weg; daarvoor is nu de QR-code op de partijkaart.",
            "Telefoon: 'Foto van het notatieformulier' opent meteen de camera; daarna leest Claude de zetten. Na het opslaan van de zetten is de analyse ook op de telefoon te bekijken.",
            "Partijkaart: de uitslagknoppen (en het potloodje) staan bovenaan, direct onder de lijn; de QR-code is wat groter.",
            "Naspelen op het digitale bord: de knop om de laatste zet te verwijderen staat nu direct naast die zet.",
            "Ratinglogboek: de kolom 'Door' is weg."
        ]),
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
