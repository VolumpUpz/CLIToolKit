using CoreUtils.Enums;
using CoreUtils.Models;
using CoreUtils.Services;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace SearchFileInFolder.Channels
{
    public class FileSearchChannel
    {
        FileStreamService _fileStreamService;
        Channel<string> _channel;
        public FileSearchChannel(FileStreamService fileStreamService)
        {
            _fileStreamService = fileStreamService;
            _channel = Channel.CreateBounded<string>(new BoundedChannelOptions(100)
            {
                FullMode = BoundedChannelFullMode.Wait,
            });
        }

        public async Task<IReadOnlyCollection<SearchFileResult>> SearchFilesAsync(string path, SearchMode searchMode, string search, HashSet<string> extensions, int workerCount,Regex compileRegex, CancellationToken cancellationToken = default)
        {
            var results = new ConcurrentBag<SearchFileResult>();

            //producer 
            var producer = Task.Run(async () =>
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories).Where(f => extensions.Contains(Path.GetExtension(f))))
                    {
                        await _channel.Writer.WriteAsync(file, cancellationToken);
                    }
                }
                finally
                {
                    _channel.Writer.Complete();
                }
            }, cancellationToken);

            //consumer
            var workers = Enumerable.Range(0, workerCount)
               .Select(_ => Task.Run(async () =>
               {
                   await foreach (var file in _channel.Reader.ReadAllAsync(cancellationToken))
                   {
                       var res = await _fileStreamService.FileStreamSearchInFileAsync(path, file, search, searchMode, compileRegex,cancellationToken);
                       foreach (var r in res)
                       {
                           results.Add(r);
                       }
                   }
               }, cancellationToken))
               .ToArray();

            await Task.WhenAll(workers.Prepend(producer));

            return results;
        }

    }
}
