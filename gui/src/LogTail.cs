using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NestOfNET
{
    /// <summary>
    /// Tail reader for the log viewer. It remembers the byte offset of the last fully read
    /// line, so a 2 s refresh only reads what was appended since the previous poll instead of
    /// re-reading the last 512 KB. A file that shrank (rotation/truncation) or grew by more
    /// than the incremental budget falls back to a full tail read.
    /// </summary>
    internal sealed class LogTailReader
    {
        private const int FullTailBytes = 512 * 1024;
        private const int MaxIncrementalBytes = 256 * 1024;
        private const int MaxBufferedLines = 4000;

        private readonly List<string> _lines = new List<string>();
        private string _path = "";
        private long _offset;

        public int BufferedLines { get { return _lines.Count; } }
        public long Offset { get { return _offset; } }

        public void Reset()
        {
            _path = "";
            _offset = 0;
            _lines.Clear();
        }

        public string[] Read(string path, int count)
        {
            try
            {
                if (!File.Exists(path))
                {
                    Reset();
                    _path = path;
                    return new string[0];
                }
                long length = new FileInfo(path).Length;
                bool reset = path != _path || length < _offset;
                if (reset)
                {
                    _path = path;
                    _lines.Clear();
                    _offset = Math.Max(0, length - FullTailBytes);
                }
                if (length > _offset)
                {
                    long delta = length - _offset;
                    if (reset || delta > MaxIncrementalBytes)
                    {
                        _offset = Math.Max(0, length - FullTailBytes);
                        _lines.Clear();
                        delta = length - _offset;
                    }
                    if (delta > 0)
                    {
                        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            stream.Seek(_offset, SeekOrigin.Begin);
                            byte[] buffer = new byte[(int)delta];
                            int read = stream.Read(buffer, 0, (int)delta);
                            int end = read > 0 ? Array.LastIndexOf(buffer, (byte)'\n', read - 1) : -1;
                            if (end >= 0)
                            {
                                string text = Encoding.UTF8.GetString(buffer, 0, end + 1);
                                _offset += end + 1;
                                AppendLines(text);
                            }
                            // A trailing partial line is deliberately not consumed: the next
                            // poll completes it. This keeps offset and line list consistent.
                        }
                    }
                }
                if (_lines.Count == 0) return new string[0];
                int start = Math.Max(0, _lines.Count - count);
                return _lines.GetRange(start, _lines.Count - start).ToArray();
            }
            catch { return new string[0]; }
        }

        private void AppendLines(string text)
        {
            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\n') continue;
                int lineEnd = i;
                if (lineEnd > start && text[lineEnd - 1] == '\r') lineEnd--;
                if (lineEnd > start) _lines.Add(text.Substring(start, lineEnd - start));
                start = i + 1;
            }
            if (_lines.Count > MaxBufferedLines) _lines.RemoveRange(0, _lines.Count - MaxBufferedLines / 2);
        }
    }

    /// <summary>
    /// Works out how the rendered log view can be updated in place. Returns a negative
    /// remove count when the view must be rebuilt; otherwise the caller removes that many
    /// leading paragraphs and appends from <paramref name="appendStart"/>.
    /// </summary>
    internal static class LogDelta
    {
        public static void Compute(List<string> rendered, List<string> filtered, bool sameView,
            out int removeCount, out int appendStart)
        {
            removeCount = -1;
            appendStart = 0;
            if (!sameView || rendered.Count == 0 || filtered.Count == 0) return;

            // Pure append (the common case): the whole view is still the prefix of the new list.
            if (rendered.Count <= filtered.Count &&
                string.Equals(filtered[rendered.Count - 1], rendered[rendered.Count - 1], StringComparison.Ordinal))
            {
                removeCount = 0;
                appendStart = rendered.Count;
                return;
            }

            // The 500-line tail window slid: find where the previous last line lives now.
            string last = rendered[rendered.Count - 1];
            for (int i = filtered.Count - 1; i >= 0; i--)
            {
                if (!string.Equals(filtered[i], last, StringComparison.Ordinal)) continue;
                int boundary = rendered.Count - 1 - i;
                if (boundary < 0) return;
                if (!string.Equals(filtered[0], rendered[boundary], StringComparison.Ordinal)) return;
                if (i > 0 && rendered.Count > 1 &&
                    !string.Equals(filtered[i - 1], rendered[rendered.Count - 2], StringComparison.Ordinal)) return;
                removeCount = boundary;
                appendStart = i + 1;
                return;
            }
        }
    }
}
