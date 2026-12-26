// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System.Text;

namespace OptiscalerClient.Services;

/// <summary>
/// Append-only UTF-8 log file with size-based rotation. <c>maxRetainedFiles</c> is the total
/// number of files kept, including the active file: the active log plus archives named
/// <c>name.1</c>, <c>name.2</c>, ... (newest archive is 1). Every I/O failure is swallowed so
/// logging can never crash or block the application.
/// </summary>
internal sealed class RotatingLogFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly object _sync = new();
    private readonly string _directory;
    private readonly string _filePath;
    private readonly long _maxBytes;
    private readonly int _maxRetainedFiles;

    public RotatingLogFile(string directory, string fileName, long maxBytes, int maxRetainedFiles)
    {
        _directory = directory;
        _filePath = Path.Combine(directory, fileName);
        _maxBytes = maxBytes > 0 ? maxBytes : 1;
        _maxRetainedFiles = Math.Max(1, maxRetainedFiles);
    }

    public string FilePath => _filePath;

    public void WriteLine(string line)
    {
        try
        {
            lock (_sync)
            {
                Directory.CreateDirectory(_directory);
                var payload = line + Environment.NewLine;
                var incomingBytes = Utf8NoBom.GetByteCount(payload);
                RotateIfNeeded(incomingBytes);
                File.AppendAllText(_filePath, payload, Utf8NoBom);
            }
        }
        catch
        {
            // Logging is best-effort: disk full, read-only installs or removed directories must
            // not surface as exceptions from a diagnostic call.
        }
    }

    private void RotateIfNeeded(int incomingBytes)
    {
        if (!File.Exists(_filePath)) return;

        long currentLength;
        try
        {
            currentLength = new FileInfo(_filePath).Length;
        }
        catch
        {
            return;
        }

        if (currentLength == 0 || currentLength + incomingBytes <= _maxBytes) return;

        if (_maxRetainedFiles <= 1)
        {
            File.Delete(_filePath);
            return;
        }

        var oldest = ArchivePath(_maxRetainedFiles - 1);
        if (File.Exists(oldest)) File.Delete(oldest);

        for (var index = _maxRetainedFiles - 2; index >= 1; index--)
        {
            var source = ArchivePath(index);
            if (File.Exists(source)) File.Move(source, ArchivePath(index + 1), overwrite: true);
        }

        File.Move(_filePath, ArchivePath(1), overwrite: true);
    }

    private string ArchivePath(int index) => $"{_filePath}.{index}";
}
