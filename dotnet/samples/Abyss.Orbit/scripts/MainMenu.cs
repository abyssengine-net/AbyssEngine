using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Orbit;

partial class MainMenu
{
    partial void OnShown() => Title.Text = "Hello from code";
    partial void OnPlayClicked() => Label.Text = "Clicked!";
}
