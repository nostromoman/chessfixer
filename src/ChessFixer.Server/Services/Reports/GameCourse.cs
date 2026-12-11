using ChessFixer.Shared.Dtos;
using ChessFixer.Shared.Enums;

namespace ChessFixer.Server.Services.Reports;

/// <summary>
/// The course of a game with moves, in a few Dutch lines for the report prompt: the opening moves, the turning points
/// according to Stockfish (the biggest mistakes, with the better move) and how it ended. With this (and the notes) the
/// AI can tell the story of the game without making up moves.
/// </summary>
public static class GameCourse
{
    /// <summary>The opening moves given (half-moves): enough to recognise the opening.</summary>
    private const int OpeningPlies = 6;

    /// <summary>At most this many turning points, the biggest first in the game order.</summary>
    private const int MaxMoments = 4;

    /// <summary>The lines about the game; empty when it has no (readable) moves.</summary>
    public static List<string> Describe(GameAnalysisDto game)
    {
        var plies = game.Plies;
        if (plies.Count == 0 || game.MoveError is not null) return [];

        var lines = new List<string>
        {
            $"Opening: {string.Join(" ", plies.Take(OpeningPlies).Select(p => p.White ? $"{p.MoveNumber}. {p.San}" : p.San))}",
            $"Lengte: {plies[^1].MoveNumber} zetten"
        };

        var moments = plies.Select((p, i) => (Ply: p, Index: i))
            .Where(x => x.Ply.Quality is MoveQuality.Mistake or MoveQuality.Blunder)
            .OrderByDescending(x => x.Ply.WinChanceLoss ?? 0)
            .Take(MaxMoments)
            .OrderBy(x => x.Index)
            .Select(x => x.Ply)
            .Select(p => $"{Label(p)}{(p.Quality == MoveQuality.Blunder ? "??" : "?")} van {(p.White ? game.White.Name : game.Black.Name)}"
                         + $" ({(p.Quality == MoveQuality.Blunder ? "blunder" : "fout")}{(p.BestSan is { } best ? $", beter was {best}" : "")})")
            .ToList();
        if (moments.Count > 0) lines.Add($"Keerpunten volgens Stockfish: {string.Join("; ", moments)}");
        else if (game.Analysis.Status == AnalysisStatus.Done) lines.Add("Volgens Stockfish geen grote fouten.");

        var last = plies[^1];
        lines.Add(last.San.EndsWith('#') ? $"Einde: {Label(last)}, mat" : $"Laatste zet: {Label(last)}");
        return lines;
    }

    private static string Label(PlyDto ply) => $"{ply.MoveNumber}.{(ply.White ? "" : "..")} {ply.San}";
}
