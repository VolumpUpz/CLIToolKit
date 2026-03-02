using CoreUtils.Enums;
using CoreUtils.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Text.RegularExpressions;

namespace CoreUtils.Services
{
    public class FileStreamService
    {
        public async Task<IReadOnlyCollection<SearchFileResult>> SearchInFileAsync(string filePath, string search, SearchMode mode, CancellationToken cancellationToken = default)
        {
            var results = new List<SearchFileResult>();

            Regex? regex = null;

            if (mode == SearchMode.Regex)
            {
                try
                {
                    regex = new Regex(search, RegexOptions.Compiled);
                }
                catch (Exception ex)
                {
                    throw new ArgumentException($"Invalid regex pattern: {ex.Message}");
                }
            }
            try
            {
                using var stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite,
                    bufferSize: 4096,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);

                using var reader = new StreamReader(stream);

                while (!reader.EndOfStream)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var line = await reader.ReadLineAsync(cancellationToken);
                    if (line is null) continue;

                    if (mode == SearchMode.Regex)
                    {
                        var matches = regex!.Matches(line);
                        foreach (Match match in matches)
                        {
                            results.Add(new SearchFileResult
                            {
                                FileName = filePath,
                                SearchPattern = match.Value,
                                //Match = match.Value
                            });
                        }
                    }
                    else
                    {
                        if (line.Contains(search, StringComparison.OrdinalIgnoreCase))
                        {
                            results.Add(new SearchFileResult
                            {
                                FileName = filePath,
                                SearchPattern = search
                            });
                        }
                    }
                }
            }
            catch (IOException ex)
            {
                // ignore file lock
                throw;
            }
            catch (Exception)
            {
                throw;
            }

            return results;
        }
    }
}
