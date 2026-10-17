using System.Buffers;
using System.IO.Pipelines;
using System.Text;
using PatientVision.Core.Network;

namespace PatientVision.Core.Tests.Network;

public class LineFramerTests
{
    private sealed class RecordingSink : IFrameSink
    {
        public readonly List<string> Lines = new();
        public readonly List<long> WireBytes = new();
        public readonly List<byte[]> Uploads = new();
        public long? Overflow;
        private readonly MemoryStream _upload = new();

        public ValueTask<FrameAction> OnLineAsync(ReadOnlySequence<byte> line, long wireBytes)
        {
            var text = Encoding.UTF8.GetString(line.ToArray());
            Lines.Add(text);
            WireBytes.Add(wireBytes);
            if (text.StartsWith("UPLOAD ", StringComparison.Ordinal))
                return ValueTask.FromResult(FrameAction.Upload(long.Parse(text["UPLOAD ".Length..])));
            return ValueTask.FromResult(text == "CLOSE" ? FrameAction.CloseSession : FrameAction.Continue);
        }

        public void OnUploadData(ReadOnlySequence<byte> chunk)
        {
            foreach (var segment in chunk) _upload.Write(segment.Span);
        }

        public ValueTask<bool> OnUploadCompleteAsync()
        {
            Uploads.Add(_upload.ToArray());
            _upload.SetLength(0);
            return ValueTask.FromResult(true);
        }

        public void OnOverflow(long bufferedBytes) => Overflow = bufferedBytes;
    }

    /// <summary>Feeds <paramref name="chunks"/> as separate writes (separate reads for the framer).</summary>
    private static async Task<RecordingSink> RunAsync(long maxLine, params byte[][] chunks)
    {
        var pipe = new Pipe();
        var sink = new RecordingSink();
        var framer = LineFramer.RunAsync(pipe.Reader, sink, maxLine, CancellationToken.None);
        foreach (var chunk in chunks)
        {
            await pipe.Writer.WriteAsync(chunk);
            await Task.Delay(5);
        }
        await pipe.Writer.CompleteAsync();
        await framer.WaitAsync(TimeSpan.FromSeconds(5));
        return sink;
    }

    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public async Task SplitsLines_AcrossReads_TrimsCr_SkipsBlankLines()
    {
        var sink = await RunAsync(1024, B("{\"a\""), B(":1}\r"), B("\n\n  \r\n{\"b\":2}\n{\"c\""), B(":3}\n"));
        Assert.Equal(new[] { "{\"a\":1}", "{\"b\":2}", "{\"c\":3}" }, sink.Lines);
        Assert.Equal(9, sink.WireBytes[0]); // includes \r\n
    }

    [Fact]
    public async Task Upload_ConsumesExactlyTheAnnouncedBytes_KeepsWhatFollows()
    {
        var payload = "line1\nline2\n{\"not\":\"a frame\"}\n";
        var all = B("UPLOAD " + Encoding.UTF8.GetByteCount(payload) + "\n" + payload + "{\"next\":1}\n");
        var sink = await RunAsync(1024, all);
        Assert.Equal(new[] { "UPLOAD " + payload.Length, "{\"next\":1}" }, sink.Lines);
        Assert.Equal(payload, Encoding.UTF8.GetString(Assert.Single(sink.Uploads)));
    }

    [Fact]
    public async Task Upload_SpanningSeveralReads_AndEmptyUpload()
    {
        var sink = await RunAsync(1024, B("UPLOAD 6\nab"), B("cd"), B("ef{\"x\":1}\nUPLOAD 0\n{\"y\":2}\n"));
        Assert.Equal(new[] { "UPLOAD 6", "{\"x\":1}", "UPLOAD 0", "{\"y\":2}" }, sink.Lines);
        Assert.Equal("abcdef", Encoding.UTF8.GetString(sink.Uploads[0]));
        Assert.Empty(sink.Uploads[1]);
    }

    [Fact]
    public async Task LongLine_InManyChunks_IsOneLine()
    {
        var big = "{\"v\":\"" + new string('x', 300_000) + "\"}";
        var bytes = B(big + "\n");
        var chunks = bytes.Chunk(4096).Select(c => c.ToArray()).ToArray();
        var sink = await RunAsync(1_000_000, chunks);
        Assert.Equal(big, Assert.Single(sink.Lines));
    }

    [Fact]
    public async Task Overflow_StopsTheFramer()
    {
        var sink = await RunAsync(100, B(new string('x', 150)), B("\n{\"after\":1}\n"));
        Assert.NotNull(sink.Overflow);
        Assert.Empty(sink.Lines);
    }

    [Fact]
    public async Task Close_StopsProcessing()
    {
        var sink = await RunAsync(100, B("{\"a\":1}\nCLOSE\n{\"b\":2}\n"));
        Assert.Equal(new[] { "{\"a\":1}", "CLOSE" }, sink.Lines);
    }

    [Theory]
    [InlineData("  {\"a\":1} \r", "{\"a\":1}")]
    [InlineData("\t\r ", "")]
    [InlineData("x", "x")]
    public void Trim(string input, string expected) =>
        Assert.Equal(expected, Encoding.UTF8.GetString(LineFramer.Trim(new ReadOnlySequence<byte>(B(input))).ToArray()));
}
