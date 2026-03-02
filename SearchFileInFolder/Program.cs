
using CoreUtils.Configurations;
using CoreUtils.Enums;
using CoreUtils.Extensions;
using CoreUtils.Models;
using CoreUtils.Services;
using Microsoft.Extensions.Configuration;
using SearchFileInFolder;
using SearchFileInFolder.Services;
using System.Collections.Concurrent;
using System.CommandLine;
using System.Text.Json;
using System.Text.RegularExpressions;

var pathOption = new Option<string>("--path")
    .Required()
    .Description("Folder path to search");

string[] mode = ["regex", "contains"];
var modeOption = new Option<string>("--mode")
    .Required()
    .Description($"Property search: {string.Join(", ", mode)}")
    .WithValidateSetIgnoreCase(mode);


var searchOption = new Option<string>("--search")
    .Required()
    .Description("Search string or regex pattern");


var root = new RootCommand("SearchFileInFolder CLI");

root.Options.Add(pathOption);
root.Options.Add(modeOption);
root.Options.Add(searchOption);



var config = AppConfiguration.Build();

string connectionString = config.GetConnectionString("DefaultConnection") ?? "";

string[] filterExtensions = config.GetSection("AppSettings:FilterExtensionFiles").Get<string[]>() ?? Array.Empty<string>();

var extensions = new HashSet<string>(filterExtensions, StringComparer.OrdinalIgnoreCase);


root.SetAction(async (parseResult, cancellationToken) =>
{
    using var spinner = new SpinnerService("Searching files...");

    Console.WriteLine();

    string path = parseResult.GetValue(pathOption)!;
    string search = parseResult.GetValue(searchOption)!;
    string mode = parseResult.GetValue(modeOption)!;

    Logger.Info($"Starting search in folder: {path} , Mode:{mode} , search word : {search}");

    try
    {
        if (!Directory.Exists(path))
        {
            throw new DirectoryNotFoundException($"Folder not found: {path}");
        }

        var files = Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories).Where(f => extensions.Contains(Path.GetExtension(f)));

        Regex? regex = null;

        if (mode.Equals("regex", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                regex = new Regex(search, RegexOptions.Compiled);
                Console.WriteLine();
                Logger.Info($"Compiled regex pattern: {search}");
            }
            catch (Exception ex)
            {
                throw new ArgumentException($"Invalid regex pattern: {ex.Message}");
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(search))
                throw new ArgumentException("Search string cannot be empty or whitespace.");
        }

        var fileStreamService = new FileStreamService();

        var uniqueDict = new ConcurrentDictionary<(string Path, string FileName, string SearchPattern, int LineNumber, string LineContent), SearchFileResult>();

        spinner.Start();

        await Parallel.ForEachAsync(files, cancellationToken, async (file, ct) =>
        {
            try
            {
                var sqlService = new SqlService(connectionString);
                var searchMode = mode.Equals("regex", StringComparison.OrdinalIgnoreCase) ? SearchMode.Regex : SearchMode.Contains;

                var results = await fileStreamService.FileStreamSearchInFileAsync(path, file, search, searchMode, ct);


                foreach (var r in results)
                {
                    uniqueDict.TryAdd((r.Path, r.FileName, r.SearchPattern, r.LineNumber, r.LineContent), r);
                    // uniqueDict.TryAdd((r.FileName, r.SearchPattern), r);
                }
            }
            catch (IOException ex)
            {
                Console.WriteLine();
                Logger.Error($"Error reading file '{file}': {ex.Message}");

            }
            catch (Exception ex)
            {
                Console.WriteLine();
                Logger.Error($"Unexpected error processing file '{file}': {ex.Message}");
            }
        });


        #region Database


        if (uniqueDict.Values?.Count > 0)
        {
            string tableName = "search_file_in_folder";

            var sqlService = new SqlService(connectionString);

            await sqlService.CreateTableIfNotExistsAsync(tableName, new Dictionary<string, string>
            {
                { "Path" , "NVARCHAR(1000)"},
                { "FileName", "NVARCHAR(1000)" },
                { "SearchPattern", "NVARCHAR(1000)" },
                { "LineNumber", "INT"},
                { "LineContent", "NVARCHAR(1000)"  }
            }, cancellationToken);

            await sqlService.DeleteAsync(tableName, "SearchPattern", search);

            await sqlService.BulkInsertAsync(tableName, uniqueDict, cancellationToken);

            //foreach (var r in uniqueDict.Values)
            //{
            //    Console.WriteLine($"{r.FileName} => {r.SearchPattern}");s
            //}
            var options = new JsonSerializerOptions
            {
                WriteIndented = true
            };



            string json = JsonSerializer.Serialize(uniqueDict.Values, options);
            Console.WriteLine();
            Logger.Success("Search results:");
            Console.WriteLine();
            Console.WriteLine(json);
            Console.WriteLine();
        }
        else
        {
            Console.WriteLine();
            Logger.Warning("No matches found.");
        }
        #endregion
        await spinner.StopAsync("Search completed.");
        // Logger.Success("Search completed.");
    }
    catch (ArgumentException ex)
    {
        Console.WriteLine();
        Logger.Error($"Input error: {ex.Message}");
    }
    catch (DirectoryNotFoundException ex)
    {
        Console.WriteLine();
        Logger.Error(ex.Message);
    }
    catch (Exception ex)
    {
        Console.WriteLine();
        Logger.Error($"Unexpected error: {ex.Message}");
    }
});

return await root.Parse(args).InvokeAsync(cancellationToken: default);