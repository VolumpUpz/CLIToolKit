using System;
using System.Collections.Generic;
using System.Text;

namespace CoreUtils.Models
{
    public class AppSettings
    {
        public List<string> FilterExtensionFiles { get; set; } = new();
        public int ChannelWorker { get; set; }
    }
}
