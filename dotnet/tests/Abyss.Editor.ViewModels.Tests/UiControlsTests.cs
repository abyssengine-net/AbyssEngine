using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The controls a UI document's menu makes, and the rules a theme is given for each: found in a
/// sheet by the control's own class, never by another that starts with it.
/// </summary>
public sealed class UiControlsTests
{
    /// <summary>
    /// A sheet styles a control where a rule's selector names its class as a whole - followed by
    /// nothing, a space, a state, a combinator or a list - and not where a longer class starts with
    /// it: <c>.text-field</c> is no rule for text. Each control's own rules style it; an element
    /// with no class needs none.
    /// </summary>
    [Fact]
    public void ASheetStylesAControlByItsOwnClass()
    {
        Assert.False(UiControls.Styles(".text-field { color: red; }", UiControls.Text));
        Assert.False(UiControls.Styles(".buttons { }", UiControls.Button));
        Assert.True(UiControls.Styles(".text-field { }", UiControls.TextField));
        Assert.True(UiControls.Styles(".text{}", UiControls.Text));
        Assert.True(UiControls.Styles(".text:hover { }", UiControls.Text));
        Assert.True(UiControls.Styles(".button, .other { }", UiControls.Button));
        Assert.True(UiControls.Styles(".toggle > .box { }", UiControls.Toggle));
        Assert.True(UiControls.Styles("body .text", UiControls.Text));
        Assert.True(UiControls.Styles(".panel.wide { }", UiControls.Panel));

        Assert.Null(UiControls.RulesOf(UiControls.Element));
        Assert.True(UiControls.Styles(string.Empty, UiControls.Element));
        Assert.Equal([], UiControls.All.Where(control => !UiControls.Styles(UiControls.RulesOf(control)!, control)).Select(control => control.Name));
    }

    /// <summary>
    /// Every control is a whole document of its elements, called what it is given, the first its
    /// own; an image dropped is an element drawing it.
    /// </summary>
    [Fact]
    public void EachControlIsADocumentOfItsElements()
    {
        foreach (NewEntity control in UiControls.All)
        {
            Assert.True(control.IsUi);
            Assert.Equal("Called", control.Document("Called", atTop: true).Entities[0].Name);
        }

        Assert.Equal(4, UiControls.Slider.Document("Volume", atTop: false).Entities.Count);

        // A dropdown's options each their own text under its list.
        List<Abyss.Core.Scenes.SceneEntity> dropdown = UiControls.Dropdown.Document("Quality", atTop: false).Entities;
        Assert.Equal(["Quality", "Label", "Arrow", "List", "Option A", "Option B", "Option C"], dropdown.Select(part => part.Name));
        Assert.All(dropdown.Skip(4), option => Assert.Contains(option.Components, component => component.Name == "UiDropdownOption"));
        Assert.True(UiControls.Styles(".dropdown.open .dropdown-arrow { }", UiControls.Dropdown));
        Assert.False(UiControls.Styles(".dropdown-list.centered { }", UiControls.Dropdown));
        Assert.False(NewEntity.Cube.IsUi);

        NewEntity dropped = UiControls.ImageOf("logo", "{\"image\":\"ui/logo.png\"}");
        Assert.True(dropped.Dropped);
        Assert.Contains(dropped.Document("logo", atTop: true).Entities[0].Components, component => component.Name == "ImageNode");
    }
}
