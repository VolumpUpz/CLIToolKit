using CoreUtils.Enums;
using CoreUtils.Models;
using Microsoft.Extensions.FileSystemGlobbing;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Text.RegularExpressions;

namespace CoreUtils.Services
{
    public class FileStreamService
    {
        public async Task<IReadOnlyCollection<SearchFileResult>> FileStreamSearchInFileAsync(string rootPath, string filePath, string search, SearchMode mode,Regex compileRegex, CancellationToken cancellationToken = default)
        {
            var results = new List<SearchFileResult>();

            //Regex? regex = null;

            //if (mode == SearchMode.Regex)
            //{
            //    try
            //    {
            //        regex = new Regex(search, RegexOptions.Compiled);
            //    }
            //    catch (Exception ex)
            //    {
            //        throw new ArgumentException($"Invalid regex pattern: {ex.Message}");
            //    }
            //}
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

                int lineNumber = 0;

                while (!reader.EndOfStream)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var line = await reader.ReadLineAsync(cancellationToken);
                    if (line is null) continue;

                    lineNumber++;

                    if (mode == SearchMode.Regex)
                    {
                        var matches = compileRegex!.Matches(line);
                        foreach (Match match in matches)
                        {
                            results.Add(new SearchFileResult
                            {
                                Path = GetProjectRelativeFolder(rootPath, filePath),
                                FileName = Path.GetFileName(filePath),
                                SearchPattern = match.Value,
                                LineNumber = lineNumber,
                                LineContent = line
                            });
                        }
                    }
                    else
                    {
                        if (line.Contains(search, StringComparison.OrdinalIgnoreCase))
                        {
                            results.Add(new SearchFileResult
                            {
                                Path = GetProjectRelativeFolder(rootPath, filePath),
                                FileName = Path.GetFileName(filePath),
                                SearchPattern = search,
                                LineNumber = lineNumber,
                                LineContent = line

                            });
                        }
                    }
                }
            }
            catch (IOException ex)
            {
                results.Add(new SearchFileResult
                {
                    Path = GetProjectRelativeFolder(rootPath, filePath),
                    FileName = Path.GetFileName(filePath),
                    SearchPattern = search,
                    LineNumber = 0,
                    LineContent = string.Empty,
                    ErrorMessage = $"IO error: {ex.Message}"
                });
            }
            catch (Exception)
            {
                results.Add(new SearchFileResult
                {
                    Path = GetProjectRelativeFolder(rootPath, filePath),
                    FileName = Path.GetFileName(filePath),
                    SearchPattern = search,
                    LineNumber = 0,
                    LineContent = string.Empty,
                    ErrorMessage = $"Unexpected error while processing the file."
                });
            }

            return results;
        }


        public static string GetProjectRelativeFolder(string root, string filePath)
        {
            var directory = Path.GetDirectoryName(filePath)!;
            var relative = Path.GetRelativePath(root, directory);

            return relative == "."
                ? Path.GetFileName(root) + @"\"
                : Path.GetFileName(root) + @"\" + relative;
        }
    }
}
