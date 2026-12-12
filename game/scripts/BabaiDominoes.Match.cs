using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Urman.Godot;

internal partial class BabaiDominoes
{
    // One deal only. At most 27 placements, 14 draws and one pass between
    // placements, with two final passes for a block. Earlier games are scores.
    private const int MaxMoves = 70;
    private readonly List<int> _moves = new(MaxMoves);
    private int[] _deal = [];
    private int _startingMine, _startingHis;
    private bool _replaying;

    private JsonElement CaptureMatch() => JsonSerializer.SerializeToElement(new
    {
        version = 1, round = _round, mine = _startingMine, his = _startingHis,
        deal = _deal, moves = _moves
    });

    private bool TryResume(JsonElement match)
    {
        static bool Number(JsonElement value, out int number)
        {
            number = 0;
            return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out number);
        }

        if (match.ValueKind != JsonValueKind.Object
            || !match.TryGetProperty("version", out var version) || !Number(version, out var v) || v != 1
            || !match.TryGetProperty("round", out var round) || !Number(round, out _round) || _round < 1
            || !match.TryGetProperty("mine", out var mine) || !Number(mine, out _myScore) || _myScore is < 0 or >= TargetScore
            || !match.TryGetProperty("his", out var his) || !Number(his, out _hisScore) || _hisScore is < 0 or >= TargetScore
            || (_myScore > 0 ? 1 : 0) + (_hisScore > 0 ? 1 : 0) >= _round
            || !match.TryGetProperty("deal", out var deal) || deal.ValueKind != JsonValueKind.Array || deal.GetArrayLength() != 28
            || !match.TryGetProperty("moves", out var moves) || moves.ValueKind != JsonValueKind.Array || moves.GetArrayLength() > MaxMoves)
            return false;

        // A double-six set has exactly 28 distinct unordered pairs. Restore
        // their original stack order, including the end we take from.
        ulong seen = 0;
        _stock.Clear();
        foreach (var tile in deal.EnumerateArray())
        {
            if (!Number(tile, out var id) || id is < 0 or > 48 || id / 7 > id % 7
                || (seen & (1UL << id)) != 0) return false;
            seen |= 1UL << id;
            _stock.Add(new(id / 7, id % 7));
        }

        // Replay the actual choices, never the AI. Zero means draw/pass. A
        // positive value identifies a hand index and the chosen end. Each
        // successful action appends once, using the same rules as live play.
        _replaying = true;
        try
        {
            StartDeal();
            foreach (var action in moves.EnumerateArray())
            {
                if (_finished || !Number(action, out var code) || code < 0) return false;
                int count = _moves.Count;
                if (code == 0) DrawOrPass();
                else
                {
                    int index = (code - 1) / 2;
                    if (index >= (_babai ? _his : _mine).Count) return false;
                    Lay(index, first: (code & 1) == 0);
                }
                if (_moves.Count == count) return false;
            }
        }
        finally { _replaying = false; }

        _settle = 0;
        if (!_finished && _line.Count > 0 && _passes == 0)
            _message = _babai ? "Продолжаем. Ход бабая" : "Продолжаем. Ваш ход";
        BeginTurn();
        return true;
    }
}
