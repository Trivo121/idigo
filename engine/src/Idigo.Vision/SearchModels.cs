using Microsoft.ML.OnnxRuntime;

namespace Idigo.Vision;

/// <summary>
/// The two halves of picture search (SigLIP 2). One turns a picture into 768 numbers, the other does the
/// same with words. A picture fits the words when their numbers point in the same direction.
/// </summary>
public static class SearchModels
{
    public const int Numbers = 768;

    /// <summary>Stored with every result. Change it with the model, so that pictures are looked at again.</summary>
    public const int Version = 1;

    public static string PictureFileName => Models.HasVnni ? "picture.onnx" : "picture-older.onnx";
    public const string WordsFileName = "words.onnx", WordListFileName = "tokenizer.json";
}

public sealed class PictureModel(string file, int threads) : IDisposable
{
    const int Side = 256;
    static readonly long[] Shape = [1, 3, Side, Side];
    readonly InferenceSession session = Models.Open(file, threads);
    readonly float[] input = new float[3 * Side * Side];

    /// <summary>The smallest useful size of a picture's short side.</summary>
    public const int Needs = Side;

    public float[] Look(Pixels picture)
    {
        // The model expects the whole picture pressed into a square, not a cut-out.
        var data = picture.Resize(Side, Side).Data;
        for (var i = 0; i < Side * Side; i++)
        {
            input[i] = data[i * 4] / 127.5f - 1;
            input[i + Side * Side] = data[i * 4 + 1] / 127.5f - 1;
            input[i + 2 * Side * Side] = data[i * 4 + 2] / 127.5f - 1;
        }
        return Run(session, input, Shape);
    }

    internal static float[] Run<T>(InferenceSession session, T[] input, long[] shape) where T : unmanaged
    {
        using var value = OrtValue.CreateTensorValueFromMemory(input, shape);
        using var options = new RunOptions();
        using var output = session.Run(options, ["input"], [value], ["numbers"]);
        return output[0].GetTensorDataAsSpan<float>().ToArray();
    }

    public void Dispose() => session.Dispose();
}

public sealed class WordModel(string file, string wordList, int threads) : IDisposable
{
    static readonly long[] Shape = [1, WordPieces.Length];
    readonly InferenceSession session = Models.Open(file, threads);
    readonly WordPieces pieces = WordPieces.Load(wordList);

    public float[] Read(string words) => PictureModel.Run(session, pieces.Cut(words), Shape);

    public void Dispose() => session.Dispose();
}
