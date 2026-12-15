using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models.Help;

namespace OptiscalerClient.Services
{
    public class HelpPageService
    {
        private HelpPageConfig? _config;

        public List<HelpPage> LoadHelpPages()
        {
            if (_config != null)
                return _config.Pages;

            try
            {
                // Single asset loader: it also covers unreadable/corrupt files, not just missing ones.
                if (!AssetConfigLoader.Instance.TryRead("help-pages.json", out var json))
                {
                    System.Diagnostics.Debug.WriteLine("[HelpPageService] help-pages.json missing or unreadable; using defaults");
                    return GetDefaultPages();
                }

                _config = AppJson.Deserialize<HelpPageConfig>(json);
                
                if (_config?.Pages != null)
                {
                    System.Diagnostics.Debug.WriteLine($"[HelpPageService] Loaded {_config.Pages.Count} pages from JSON");
                }
                
                return _config?.Pages ?? GetDefaultPages();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[HelpPageService] Error loading help pages: {ex.Message}");
                return GetDefaultPages();
            }
        }

        private static List<HelpPage> GetDefaultPages()
        {
            return new List<HelpPage>
            {
                new HelpPage
                {
                    Id = "about",
                    Title = "About & Feedback",
                    Icon = "&#xF4A4;",
                    Sections = new List<HelpSection>
                    {
                        new HelpSection { Type = "app-info" },
                        new HelpSection { Type = "version-management-info" },
                        new HelpSection { Type = "feedback" }
                    }
                }
            };
        }
    }
}
