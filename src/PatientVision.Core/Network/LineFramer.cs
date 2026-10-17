using System.Buffers;
using System.IO.Pipelines;

namespace PatientVision.Core.Network;

/// <summary>What the framer does after a line was handled.</summary>
internal readonly record struct FrameAction(long UploadBytes, bool Close)
{
    public static readonly FrameAction Continue = new(-1, false);
    public static readonly FrameAction CloseSession = new(-1, true);

    /// <summary>The next <paramref name="bytes"/> raw bytes are an upload payload, not lines.</summary>
    public static FrameAction Upload(long bytes) => new(bytes, false);
}

/// <summary>Receives the framer's output. Calls are sequential (one session = one framer loop).</summary>
internal interface IFrameSink
{
    /// <summary>One complete, non-blank line without its terminator; surrounding whitespace and <c>\r</c> trimmed.
    /// <paramref name="wireBytes"/> counts the bytes consumed including the <c>\n</c>.</summary>
    ValueTask<FrameAction> OnLineAsync(ReadOnlySequence<byte> line, long wireBytes);

    /// <summary>A slice of an upload payload (valid only during the call).</summary>
    void OnUploadData(ReadOnlySequence<byte> chunk);

    /// <summary>The announced number of payload bytes has arrived. Return false to close the session.</summary>
    ValueTask<bool> OnUploadCompleteAsync();

    /// <summary>The peer sent more than the line limit without a newline; the session closes.</summary>
    void OnOverflow(long bufferedBytes);
}

/// <summary>
/// NDJSON framing over a <see cref="PipeReader"/> (TemplateTCPServer's <c>ClientSession::run</c> on Pipelines):
/// lines split on <c>\n</c> with <see cref="SequenceReader{T}.TryReadTo(out ReadOnlySequence{T}, T, bool)"/>, a scan
/// cursor so a multi-MB line is never rescanned from its start, a maximum line length, and exact upload handling:
/// after an <c>upload</c> header exactly N raw bytes are handed to the sink and any bytes after them (e.g. the next
/// <c>query</c> in the same TCP packet) stay in the stream for line parsing.
/// </summary>
internal static class LineFramer
{
    public static async Task RunAsync(PipeReader reader, IFrameSink sink, long maxLineBytes, CancellationToken ct)
    {
        long scanned = 0;          // bytes of the current partial line already searched for '\n'
        long uploadRemaining = -1; // >= 0 while raw upload bytes are being consumed
        try
        {
            while (true)
            {
                var result = await reader.ReadAsync(ct).ConfigureAwait(false);
                var buffer = result.Buffer;
                var close = false;

                while (!close)
                {
                    if (uploadRemaining >= 0)
                    {
                        if (uploadRemaining > 0)
                        {
                            if (buffer.IsEmpty) break;
                            var take = Math.Min(buffer.Length, uploadRemaining);
                            sink.OnUploadData(buffer.Slice(0, take));
                            buffer = buffer.Slice(take);
                            uploadRemaining -= take;
                            if (uploadRemaining > 0) break;
                        }
                        uploadRemaining = -1;
                        close = !await sink.OnUploadCompleteAsync().ConfigureAwait(false);
                        continue;
                    }

                    if (!TryReadLine(ref buffer, ref scanned, out var line, out var consumed)) break;
                    if (line.IsEmpty) continue;

                    var action = await sink.OnLineAsync(line, consumed).ConfigureAwait(false);
                    if (action.Close) close = true;
                    else if (action.UploadBytes >= 0) uploadRemaining = action.UploadBytes;
                }

                if (close)
                {
                    reader.AdvanceTo(buffer.End);
                    return;
                }
                if (uploadRemaining < 0 && buffer.Length > maxLineBytes)
                {
                    sink.OnOverflow(buffer.Length);
                    reader.AdvanceTo(buffer.End);
                    return;
                }
                reader.AdvanceTo(buffer.Start, buffer.End);
                if (result.IsCompleted || result.IsCanceled) return;
            }
        }
        finally
        {
            await reader.CompleteAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Cuts the next <c>\n</c>-terminated line off <paramref name="buffer"/>, searching only past the
    /// <paramref name="scanned"/> bytes already known to hold no newline. On success the line is trimmed and
    /// <paramref name="consumed"/> counts it with its terminator.
    /// </summary>
    private static bool TryReadLine(ref ReadOnlySequence<byte> buffer, ref long scanned, out ReadOnlySequence<byte> line, out long consumed)
    {
        var reader = new SequenceReader<byte>(buffer);
        reader.Advance(scanned);
        if (!reader.TryReadTo(out ReadOnlySequence<byte> _, (byte)'\n', advancePastDelimiter: true))
        {
            scanned = buffer.Length;
            line = default;
            consumed = 0;
            return false;
        }
        consumed = reader.Consumed;
        line = Trim(buffer.Slice(0, consumed - 1));
        buffer = buffer.Slice(consumed);
        scanned = 0;
        return true;
    }

    /// <summary>Strips ASCII whitespace (space, tab, CR) from both ends.</summary>
    internal static ReadOnlySequence<byte> Trim(ReadOnlySequence<byte> line)
    {
        var sr = new SequenceReader<byte>(line);
        var lead = sr.AdvancePastAny((byte)' ', (byte)'\t', (byte)'\r');
        if (lead == line.Length) return ReadOnlySequence<byte>.Empty;
        line = line.Slice(lead);

        long trail = 0;
        var end = line.Length;
        while (trail < end && IsSpace(line.Slice(end - trail - 1, 1).FirstSpan[0])) trail++;
        return trail == 0 ? line : line.Slice(0, end - trail);
    }

    private static bool IsSpace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\r';
}
