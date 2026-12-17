using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PlanBuild.Client
{
    // Writing a file this call just created. If writing fails, the stream is closed and the file removed,
    // so no truncated file is left to block the name. On a full disk the stream's own flush throws again
    // from Dispose; that second error is swallowed so the delete still runs. The final Flush is inside
    // the try, so a failure that would otherwise surface only when the caller disposes is caught too.
    internal static class NewFile
    {
        public static void WriteOrRemove(Stream stream, Action<Stream> write, Action remove)
        {
            try
            {
                write(stream);
                stream.Flush();
            }
            catch
            {
                try { stream.Dispose(); }
                catch (Exception ex) when (IsFileError(ex)) { }
                try { remove(); }
                catch (Exception ex) when (IsFileError(ex)) { }
                throw;
            }
        }

        public static void WriteLinesOrRemove(Stream stream, string path, IEnumerable<string> lines, Encoding encoding, string newLine) =>
            WriteOrRemove(stream, s =>
            {
                var writer = new StreamWriter(s, encoding) { NewLine = newLine };
                foreach (string line in lines) writer.WriteLine(line);
                writer.Flush();
            }, () => File.Delete(path));

        public static bool IsFileError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException ||
            ex is ArgumentException || ex is NotSupportedException;
    }
}
