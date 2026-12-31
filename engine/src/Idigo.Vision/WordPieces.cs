using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Idigo.Vision;

/// <summary>
/// Cuts a search into the pieces that the word model knows, such as "time" and "table". This is the usual
/// "byte pair" method: start with single letters, and join the pair that comes first in the list, until
/// no pair is left. Known answers are in golden.json, made by research/make_models.py.
/// </summary>
public sealed class WordPieces
{
    public const int Length = 64;
    const long End = 1;

    readonly Dictionary<string, int> ids = [];
    readonly Dictionary<(string, string), int> pairs = [];

    public static WordPieces Load(string file)
    {
        var result = new WordPieces();
        var reader = new Utf8JsonReader(File.ReadAllBytes(file));
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 2) continue;
            if (reader.ValueTextEquals("vocab"))
            {
                reader.Read();
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    var piece = reader.GetString()!;
                    reader.Read();
                    result.ids[piece] = reader.GetInt32();
                }
            }
            else if (reader.ValueTextEquals("merges"))
            {
                reader.Read();
                while (reader.Read() && reader.TokenType == JsonTokenType.StartArray)
                {
                    reader.Read();
                    var left = reader.GetString()!;
                    reader.Read();
                    result.pairs.TryAdd((left, reader.GetString()!), result.pairs.Count);
                    reader.Read();
                }
            }
        }
        return result.ids.Count > 0 && result.pairs.Count > 0 ? result : throw new InvalidDataException("The word list is not usable.");
    }

    /// <summary>The model learned from text without capitals and punctuation.</summary>
    public static string Clean(string text)
    {
        var letters = text.Replace('_', ' ').Where(c => !(char.IsAscii(c) && (char.IsPunctuation(c) || char.IsSymbol(c))));
        return string.Join(' ', string.Concat(letters).ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public long[] Cut(string text)
    {
        var pieces = new List<string>();
        foreach (var letter in Clean(text).Replace(' ', '▁').EnumerateRunes())
        {
            var piece = letter.ToString();
            // A letter that is not in the list is spelled out as bytes.
            if (ids.ContainsKey(piece)) pieces.Add(piece);
            else pieces.AddRange(Encoding.UTF8.GetBytes(piece).Select(b => $"<0x{b:X2}>"));
        }
        while (true)
        {
            var (best, at) = (int.MaxValue, -1);
            for (var i = 0; i + 1 < pieces.Count; i++)
                if (pairs.TryGetValue((pieces[i], pieces[i + 1]), out var place) && place < best) (best, at) = (place, i);
            if (at < 0) break;
            pieces[at] += pieces[at + 1];
            pieces.RemoveAt(at + 1);
        }
        var result = new long[Length];
        var count = Math.Min(pieces.Count, Length - 1);
        for (var i = 0; i < count; i++) result[i] = ids[pieces[i]];
        result[count] = End;
        return result;
    }
}
