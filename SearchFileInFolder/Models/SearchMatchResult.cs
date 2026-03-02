using System;
using System.Collections.Generic;
using System.Text;

namespace SearchFileInFolder.Models
{
    public class SearchMatchResult
    {
        public string Path { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string SearchPattern { get; set; } = string.Empty;

        public int LineNumber { get; set; } = 0;
        public string LineContent { get; set; } = string.Empty;
    }
}
