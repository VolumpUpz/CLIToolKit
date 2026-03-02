using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Text;

namespace CoreUtils.Configurations
{
    public static class AppConfiguration
    {
        public static IConfiguration Build(string? environment = null)
        {
            environment ??=
                Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                ?? "Production";

            return new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: false)
                .AddJsonFile($"appsettings.{environment}.json", optional: true)
                .AddUserSecrets(typeof(AppConfiguration).Assembly)
                .AddEnvironmentVariables()
                .Build();
        }
    }
}
