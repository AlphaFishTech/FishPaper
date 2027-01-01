using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Diagnostics;

namespace FishPaper.Pages
{
    public sealed partial class AboutPage : Page
    {
        public AboutPage()
        {
            this.InitializeComponent();
        }

        private void OpenProjectGit_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl("https://github.com/AlphaFishTech/FishPaper");
        }

        private void OpenAuthorGit_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl("https://github.com/AlphaFishTech");
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch { }
        }
    }
}
