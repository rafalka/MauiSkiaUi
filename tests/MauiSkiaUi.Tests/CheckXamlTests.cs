using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>The migration skill's XAML checker (plugins/skiaui-migration/.../check_xaml.py).</summary>
public class CheckXamlTests
{
    [Fact]
    public void ReportsTemplateBindingsOnCustomDrawnControls()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "CardView.cs"), "public class CardView : SkUiContentView { }");
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                             xmlns:local="clr-namespace:App">
                  <sk:SkUiVerticalStackLayout>
                    <local:CardView Title="{TemplateBinding Title}" />
                    <local:CardView Title="{Binding Title, Source={RelativeSource AncestorType={x:Type local:CardView}}}" />
                  </sk:SkUiVerticalStackLayout>
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var error = Assert.Single(output.Split('\n'), line => line.Contains("error:"));
            Assert.Contains("Page.xaml:5:", error);
            Assert.Contains("TemplateBinding", error);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void ReportsOnlyTheGestureRecognizersDrawnViewsDoNotRun()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiGrid>
                    <sk:SkUiGrid.GestureRecognizers>
                      <TapGestureRecognizer NumberOfTapsRequired="3" Buttons="Secondary" />
                      <SwipeGestureRecognizer Direction="Left" />
                      <PanGestureRecognizer />
                      <PinchGestureRecognizer />
                      <PointerGestureRecognizer />
                      <PanGestureRecognizer TouchPoints="2" />
                      <PanGestureRecognizer TouchPoints="{Binding Fingers}" />
                      <PanGestureRecognizer TouchPoints="0" />
                      <DragGestureRecognizer />
                    </sk:SkUiGrid.GestureRecognizers>
                  </sk:SkUiGrid>
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var errors = output.Split('\n').Where(line => line.Contains("error:")).ToArray();
            Assert.Equal(2, errors.Length);
            Assert.Contains(errors, error => error.Contains("Page.xaml:12:") && error.Contains("TouchPoints=0"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:13:") && error.Contains("DragGestureRecognizer"));
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void ReportsMauiOnlyCarouselMembersAndSuggestsTheDrawnCarousel()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiGrid>
                    <sk:SkUiCarouselView ItemsSource="{Binding Photos}" Loop="False" ItemsUpdatingScrollMode="KeepLastItemInView">
                      <sk:SkUiCarouselView.ItemsLayout>
                        <LinearItemsLayout Orientation="Horizontal" ItemSpacing="12" />
                      </sk:SkUiCarouselView.ItemsLayout>
                    </sk:SkUiCarouselView>
                    <sk:SkUiIndicatorView IndicatorTemplate="{StaticResource Dot}" />
                    <CarouselView />
                  </sk:SkUiGrid>
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var lines = output.Split('\n');
            // ItemsLayout, ItemsUpdatingScrollMode and IndicatorTemplate port as they are (1.2): only the native carousel
            // inside the drawn tree is reported, and the drawn one replaces it.
            var error = Assert.Single(lines, line => line.Contains("error:"));
            Assert.Contains("Page.xaml:10:", error);
            Assert.Contains("SkUiCarouselView", error);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void SuggestsTheDrawnPickerAndChecksItsRows()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiVerticalStackLayout>
                    <Picker ItemsSource="{Binding Stores}" />
                    <sk:SkUiPicker ItemsSource="{Binding Paints}">
                      <sk:SkUiPicker.ItemTemplate>
                        <DataTemplate>
                          <Label Text="{Binding Name}" />
                        </DataTemplate>
                      </sk:SkUiPicker.ItemTemplate>
                    </sk:SkUiPicker>
                    <sk:SkUiMauiContentView>
                      <DatePicker />
                    </sk:SkUiMauiContentView>
                    <TimePicker Time="{Binding Alarm}" />
                  </sk:SkUiVerticalStackLayout>
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var errors = output.Split('\n').Where(line => line.Contains("error:")).ToArray();
            Assert.Equal(3, errors.Length);
            // A wrapped native date picker is allowed; a bare time picker: the drawn one replaces it.
            Assert.Contains(errors, error => error.Contains("Page.xaml:15:") && error.Contains("SkUiTimePicker"));
            // The native picker: the drawn one replaces it (and needs a presenter); a native row in the drawn list's template.
            Assert.Contains(errors, error => error.Contains("Page.xaml:4:") && error.Contains("SkUiPicker") && error.Contains("PopupPresenter"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:8:") && error.Contains("SkUiLabel"));
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void ReportsMauiOnlyCollectionViewMembersAndNativeLists()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiGrid>
                    <sk:SkUiCollectionView ItemsSource="{Binding Orders}" IsGrouped="True" Header="Orders" Footer="{Binding Summary}"
                                           SelectionMode="Multiple" ItemsLayout="VerticalGrid, 2" CanReorderItems="True" CanMixGroups="True"
                                           ItemTemplateSelector="{StaticResource Rows}" />
                    <CollectionView />
                  </sk:SkUiGrid>
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var errors = output.Split('\n').Where(line => line.Contains("error:")).ToArray();
            Assert.Equal(2, errors.Length); // grouping, multiple selection, ItemsLayout, reordering and a string header port as is
            Assert.Contains(errors, error => error.Contains("ItemTemplateSelector"));
            Assert.DoesNotContain(errors, error => error.Contains("CanReorderItems") || error.Contains("CanMixGroups"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:7:") && error.Contains("sk:SkUiCollectionView"));
            // A data footer converts to a template bound through the list's context.
            Assert.Contains(output.Split('\n'), line => line.Contains("warning:") && line.Contains("Footer=\"{Binding Summary}\"") && line.Contains("{Binding Info.Title}"));
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void AcceptsMauiSwipeItemsInSwipeViewsAndReportsNativeItemViews()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiVerticalStackLayout>
                    <sk:SkUiSwipeView>
                      <sk:SkUiSwipeView.LeftItems>
                        <SwipeItems Mode="Execute">
                          <SwipeItem Text="Delete" BackgroundColor="Red" />
                          <sk:SkUiSwipeItemView>
                            <sk:SkUiLabel Text="Drawn" />
                          </sk:SkUiSwipeItemView>
                          <SwipeItemView>
                            <Label Text="Native" />
                          </SwipeItemView>
                        </SwipeItems>
                      </sk:SkUiSwipeView.LeftItems>
                      <sk:SkUiSwipeView.RightItems>
                        <SwipeItems>
                          <sk:SkUiSwipeItemView>
                            <Label Text="Native label" />
                          </sk:SkUiSwipeItemView>
                        </SwipeItems>
                      </sk:SkUiSwipeView.RightItems>
                      <sk:SkUiLabel Text="Row" />
                    </sk:SkUiSwipeView>
                    <SwipeView />
                  </sk:SkUiVerticalStackLayout>
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            Assert.DoesNotContain("warning:", output); // drawn item views are not surfaces of their own
            var errors = output.Split('\n').Where(line => line.Contains("error:")).ToArray();
            Assert.Equal(3, errors.Length);
            Assert.Contains(errors, error => error.Contains("Page.xaml:11:") && error.Contains("sk:SkUiSwipeItemView"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:19:") && error.Contains("SkUiLabel"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:25:") && error.Contains("SkUiSwipeView"));
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void MapsRefreshViewsAndReportsAListRefreshingInsideOne()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiVerticalStackLayout>
                    <sk:SkUiRefreshView Command="{Binding Refresh}">
                      <sk:SkUiScrollView>
                        <sk:SkUiLabel Text="Feed" />
                      </sk:SkUiScrollView>
                    </sk:SkUiRefreshView>
                    <sk:SkUiRefreshView>
                      <sk:SkUiCollectionView IsPullToRefreshEnabled="True" />
                    </sk:SkUiRefreshView>
                    <sk:SkUiRefreshView>
                      <sk:SkUiCollectionView IsPullToRefreshEnabled="False" />
                    </sk:SkUiRefreshView>
                    <sk:SkUiCollectionView IsPullToRefreshEnabled="True" />
                    <RefreshView />
                  </sk:SkUiVerticalStackLayout>
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var errors = output.Split('\n').Where(line => line.Contains("error:")).ToArray();
            Assert.Equal(2, errors.Length);
            Assert.Contains(errors, error => error.Contains("Page.xaml:10:") && error.Contains("both would refresh"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:16:") && error.Contains("SkUiRefreshView"));
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void SuggestsTheDrawnAvatarForTheToolkitsAvatar()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit">
                  <sk:SkUiVerticalStackLayout>
                    <mct:AvatarView Text="ZS" />
                    <sk:SkUiAvatarView Text="ZS" />
                  </sk:SkUiVerticalStackLayout>
                  <mct:AvatarView Text="outside the drawn tree" />
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var errors = output.Split('\n').Where(line => line.Contains("error:")).ToArray();
            var error = Assert.Single(errors);
            Assert.Contains("Page.xaml:5:", error);
            Assert.Contains("sk:SkUiAvatarView", error);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void SuggestsTheDrawnToolkitLayoutsForTheToolkitsLayouts()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                             xmlns:skct="clr-namespace:MauiSkiaUi.CommunityToolkit;assembly=MauiSkiaUi.CommunityToolkit"
                             xmlns:mct="http://schemas.microsoft.com/dotnet/2022/maui/toolkit">
                  <sk:SkUiVerticalStackLayout>
                    <mct:DockLayout />
                    <mct:UniformItemsLayout />
                    <skct:SkUiDockLayout>
                      <sk:SkUiLabel Text="Top" mct:DockLayout.DockPosition="Top" />
                    </skct:SkUiDockLayout>
                    <skct:SkUiUniformItemsLayout MaxColumns="3">
                      <sk:SkUiLabel Text="1" />
                    </skct:SkUiUniformItemsLayout>
                  </sk:SkUiVerticalStackLayout>
                  <mct:DockLayout />
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var errors = output.Split('\n').Where(line => line.Contains("error:")).ToArray();
            Assert.Equal(2, errors.Length);
            Assert.Contains("Page.xaml:6:", errors[0]);
            Assert.Contains("SkUiDockLayout", errors[0]);
            Assert.Contains("Page.xaml:7:", errors[1]);
            Assert.Contains("SkUiUniformItemsLayout", errors[1]);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void FixRewritesTemplateBindingsOfDrawnControls()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "CardView.cs"), "public class CardView : SkUiContentView { }");
            var page = Path.Combine(project.FullName, "Page.xaml");
            File.WriteAllText(page, """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                             xmlns:local="clr-namespace:App">
                  <ContentPage.Resources>
                    <Style TargetType="local:CardView">
                      <Setter Property="ControlTemplate">
                        <ControlTemplate>
                          <sk:SkUiBorder Stroke="{TemplateBinding BorderColor}">
                            <sk:SkUiLabel Text="{Binding Title, Source={RelativeSource TemplatedParent}, StringFormat='{0}!'}" />
                          </sk:SkUiBorder>
                        </ControlTemplate>
                      </Setter>
                    </Style>
                    <ControlTemplate x:Key="Native" TargetType="ContentView">
                      <Label Text="{TemplateBinding Title}" />
                    </ControlTemplate>
                  </ContentPage.Resources>
                  <sk:SkUiVerticalStackLayout>
                    <local:CardView Title="Hello" />
                  </sk:SkUiVerticalStackLayout>
                </ContentPage>
                """);
            var (exitCode, output) = Run(project.FullName, "--fix");
            Assert.Equal(0, exitCode);
            Assert.Equal(2, output.Split('\n').Count(line => line.Contains("fixed:")));
            var fixedXaml = File.ReadAllText(page);
            Assert.Contains("Stroke=\"{Binding BorderColor, Source={RelativeSource AncestorType={x:Type local:CardView}}}\"", fixedXaml);
            Assert.Contains("Text=\"{Binding Title, Source={RelativeSource AncestorType={x:Type local:CardView}}, StringFormat='{0}!'}\"", fixedXaml);
            Assert.Contains("""<Label Text="{TemplateBinding Title}" />""", fixedXaml); // a native control's template: MAUI resolves it
            Assert.Equal(0, Run(project.FullName).ExitCode); // nothing left to report
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void FixBindsADataHeadersTemplateThroughTheListsContext()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            var page = Path.Combine(project.FullName, "Page.xaml");
            File.WriteAllText(page, """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiCollectionView ItemsSource="{Binding Monkeys}"
                                         Header="{Binding Info}">
                    <sk:SkUiCollectionView.HeaderTemplate>
                      <DataTemplate>
                        <sk:SkUiVerticalStackLayout BindableLayout.ItemsSource="{Binding Tags}">
                          <sk:SkUiLabel Text="{Binding Title}" TextColor="{Binding Color, Source={StaticResource Theme}}" />
                          <sk:SkUiLabel Text="{Binding}" />
                          <BindableLayout.ItemTemplate>
                            <DataTemplate><sk:SkUiLabel Text="{Binding Name}" /></DataTemplate>
                          </BindableLayout.ItemTemplate>
                        </sk:SkUiVerticalStackLayout>
                      </DataTemplate>
                    </sk:SkUiCollectionView.HeaderTemplate>
                  </sk:SkUiCollectionView>
                </ContentPage>
                """);
            var (_, output) = Run(project.FullName, "--fix");
            Assert.Contains(output.Split('\n'), line => line.Contains("fixed:") && line.Contains("3 binding(s)"));
            var fixedXaml = File.ReadAllText(page);
            Assert.DoesNotContain("Header=", fixedXaml);
            Assert.Contains("BindableLayout.ItemsSource=\"{Binding Info.Tags}\"", fixedXaml);
            Assert.Contains("""<sk:SkUiLabel Text="{Binding Info.Title}" TextColor="{Binding Color, Source={StaticResource Theme}}" />""", fixedXaml);
            Assert.Contains("""<sk:SkUiLabel Text="{Binding Info}" />""", fixedXaml);
            Assert.Contains("""<sk:SkUiLabel Text="{Binding Name}" />""", fixedXaml); // the nested template binds to its own items
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void FixKeepsTheFilesEncodingAndLineEndingsAndOnlyReadsPathEqualsAsANamedPath()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            var page = Path.Combine(project.FullName, "Page.xaml");
            var xaml = """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiCollectionView ItemsSource="{Binding Monkeys}" Header="{Binding Info}">
                    <sk:SkUiCollectionView.HeaderTemplate>
                      <DataTemplate>
                        <sk:SkUiVerticalStackLayout>
                          <sk:SkUiLabel Text="{Binding PathName}" />
                          <sk:SkUiLabel Text="{Binding Path=Title}" />
                        </sk:SkUiVerticalStackLayout>
                      </DataTemplate>
                    </sk:SkUiCollectionView.HeaderTemplate>
                  </sk:SkUiCollectionView>
                </ContentPage>
                """.ReplaceLineEndings("\r\n");
            File.WriteAllText(page, xaml, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            Run(project.FullName, "--fix");
            var bytes = File.ReadAllBytes(page);
            Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
            var fixedXaml = System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            Assert.Equal(xaml.Split("\r\n").Length, fixedXaml.Split("\r\n").Length);
            Assert.DoesNotContain("\n", fixedXaml.Replace("\r\n", ""));
            Assert.Contains("""<sk:SkUiLabel Text="{Binding Info.PathName}" />""", fixedXaml);
            Assert.Contains("""<sk:SkUiLabel Text="{Binding Path=Info.Title}" />""", fixedXaml);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void FixTakesADataHeadersPathWithAModeAndLeavesConvertersToTheApp()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            var page = Path.Combine(project.FullName, "Page.xaml");
            File.WriteAllText(page, """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiVerticalStackLayout>
                    <sk:SkUiCollectionView Header="{Binding Path=Info, Mode=OneWay}">
                      <sk:SkUiCollectionView.HeaderTemplate>
                        <DataTemplate><sk:SkUiLabel Text="{Binding Title}" /></DataTemplate>
                      </sk:SkUiCollectionView.HeaderTemplate>
                    </sk:SkUiCollectionView>
                    <sk:SkUiCollectionView Footer="{Binding Info, Converter={StaticResource Summary}}">
                      <sk:SkUiCollectionView.FooterTemplate>
                        <DataTemplate><sk:SkUiLabel Text="{Binding Title}" /></DataTemplate>
                      </sk:SkUiCollectionView.FooterTemplate>
                    </sk:SkUiCollectionView>
                  </sk:SkUiVerticalStackLayout>
                </ContentPage>
                """);
            var (_, output) = Run(project.FullName, "--fix");
            var lines = output.Split('\n');
            Assert.Contains(lines, line => line.Contains("fixed:") && line.Contains("Header="));
            Assert.Contains(lines, line => line.Contains("warning:") && line.Contains("Footer=") && line.Contains("moving Converter"));
            var fixedXaml = File.ReadAllText(page);
            Assert.DoesNotContain("Header=", fixedXaml);
            Assert.Contains("<sk:SkUiLabel Text=\"{Binding Info.Title}\" />", fixedXaml);
            Assert.Contains("Footer=\"{Binding Info, Converter={StaticResource Summary}}\"", fixedXaml); // left to the app
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void FixConvertsPlatformSpecificsWithADrawnMemberAndReportsTheRest()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            var page = Path.Combine(project.FullName, "Page.xaml");
            File.WriteAllText(page, """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                             xmlns:ios="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;assembly=Microsoft.Maui.Controls"
                             xmlns:android="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;assembly=Microsoft.Maui.Controls">
                  <sk:SkUiVerticalStackLayout>
                    <sk:SkUiEntry ios:Entry.CursorColor="Red" android:Entry.ImeOptions="Search" />
                    <sk:SkUiPicker ios:Picker.UpdateMode="WhenFinished" />
                    <sk:SkUiEntry ios:Entry.AdjustsFontSizeToFitWidth="True" android:Entry.ImeOptions="Previous" />
                    <sk:SkUiSlider ios:Slider.UpdateOnTap="True" />
                  </sk:SkUiVerticalStackLayout>
                </ContentPage>
                """);
            Assert.Equal(1, Run(project.FullName).ExitCode); // the convertible ones are errors until converted
            var (exitCode, output) = Run(project.FullName, "--fix");
            Assert.Equal(0, exitCode);
            var lines = output.Split('\n');
            Assert.Equal(4, lines.Count(line => line.Contains("fixed:")));
            Assert.Equal(2, lines.Count(line => line.Contains("warning:") && line.Contains("ignored")));
            var fixedXaml = File.ReadAllText(page);
            Assert.Contains("ShrinkToFit=\"{OnPlatform iOS=True, MacCatalyst=True}\"", fixedXaml);
            Assert.Contains("""<sk:SkUiEntry CaretColor="{OnPlatform iOS=Red, MacCatalyst=Red}" ReturnType="{OnPlatform Android=Search}" />""", fixedXaml);
            Assert.Contains("""<sk:SkUiPicker UpdateMode="{OnPlatform iOS=WhenFinished, MacCatalyst=WhenFinished}" />""", fixedXaml);

            File.WriteAllText(page, File.ReadAllText(page).Replace("CaretColor=\"{OnPlatform iOS=Red, MacCatalyst=Red}\"", "ios:Entry.CursorColor=\"Red\""));
            Run(project.FullName, "--fix", "--all-platforms");
            Assert.Contains("CaretColor=\"Red\"", File.ReadAllText(page));
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    /// <summary>A swipe view's transition set for iOS and Android becomes one attribute; a ripple's color becomes the press color (1.22 B8).</summary>
    [Fact]
    public void FixConvertsSwipeTransitionsAndRippleColors()
    {
        const string page = """
            <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                         xmlns:ios="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;assembly=Microsoft.Maui.Controls"
                         xmlns:android="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;assembly=Microsoft.Maui.Controls">
              <sk:SkUiVerticalStackLayout>
                <sk:SkUiSwipeView ios:SwipeView.SwipeTransitionMode="Drag" Threshold="80" android:SwipeView.SwipeTransitionMode="Reveal" />
                <sk:SkUiSwipeView ios:SwipeView.SwipeTransitionMode="Reveal" android:SwipeView.SwipeTransitionMode="Reveal" />
                <sk:SkUiSwipeView android:SwipeView.SwipeTransitionMode="Reveal" />
                <sk:SkUiButton android:Button.RippleColor="Red" />
                <sk:SkUiImageButton android:ImageButton.RippleColor="{StaticResource Ripple}" />
              </sk:SkUiVerticalStackLayout>
            </ContentPage>
            """;
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            var path = Path.Combine(project.FullName, "Page.xaml");
            File.WriteAllText(path, page);
            Assert.Equal(1, Run(project.FullName).ExitCode);
            var (exitCode, output) = Run(project.FullName, "--fix");
            Assert.Equal(0, exitCode);
            Assert.Equal(7, output.Split('\n').Count(line => line.Contains("fixed:")));
            Assert.Contains("drawn over the image", output);
            var fixedXaml = File.ReadAllText(path);
            Assert.Contains("""<sk:SkUiSwipeView SwipeTransitionMode="{OnPlatform iOS=Drag, MacCatalyst=Drag, Android=Reveal}" Threshold="80" />""", fixedXaml);
            Assert.Contains("""<sk:SkUiSwipeView SwipeTransitionMode="{OnPlatform iOS=Reveal, MacCatalyst=Reveal, Android=Reveal}" />""", fixedXaml);
            Assert.Contains("""<sk:SkUiSwipeView SwipeTransitionMode="{OnPlatform Android=Reveal}" />""", fixedXaml);
            Assert.Contains("""<sk:SkUiButton PressEffectColor="{OnPlatform Android=Red}" />""", fixedXaml);
            Assert.Contains("""<sk:SkUiImageButton PressEffectColor="{OnPlatform Android={StaticResource Ripple}}" />""", fixedXaml);

            // The plain value where the platforms agree; what they disagree on stays per platform.
            File.WriteAllText(path, page);
            Run(project.FullName, "--fix", "--all-platforms");
            fixedXaml = File.ReadAllText(path);
            Assert.Contains("""<sk:SkUiSwipeView SwipeTransitionMode="{OnPlatform iOS=Drag, MacCatalyst=Drag, Android=Reveal}" Threshold="80" />""", fixedXaml);
            Assert.Equal(2, fixedXaml.Split("""<sk:SkUiSwipeView SwipeTransitionMode="Reveal" />""").Length - 1);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    /// <summary>Windows' pull direction (the finger's) becomes the pulled edge (1.22 B9).</summary>
    [Theory]
    [InlineData("TopToBottom", "Top")]
    [InlineData("BottomToTop", "Bottom")]
    [InlineData("LeftToRight", "Left")]
    [InlineData("RightToLeft", "Right")]
    public void FixConvertsTheRefreshPullDirectionToTheEdge(string direction, string edge)
    {
        Assert.True(Enum.IsDefined(Enum.Parse<Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific.RefreshView.RefreshPullDirection>(direction)));
        Assert.True(Enum.IsDefined(Enum.Parse<SkUiRefreshEdge>(edge)));
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            var path = Path.Combine(project.FullName, "Page.xaml");
            File.WriteAllText(path, $"""
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                             xmlns:windows="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific;assembly=Microsoft.Maui.Controls">
                  <sk:SkUiRefreshView windows:RefreshView.RefreshPullDirection="{direction}" />
                </ContentPage>
                """);
            Assert.Equal(1, Run(project.FullName).ExitCode);
            var (exitCode, output) = Run(project.FullName, "--fix");
            Assert.Equal(0, exitCode);
            Assert.Contains("IsMousePullEnabled", output);
            Assert.Contains($$"""<sk:SkUiRefreshView RefreshEdge="{OnPlatform WinUI={{edge}}}" />""", File.ReadAllText(path));
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void FixAddsTheSelectionModeConverterToBindingsFromMauisSelectionMode()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "ViewModels.cs"), """
                using CommunityToolkit.Mvvm.ComponentModel;
                namespace App;
                public partial class ListModel : ObservableObject
                {
                    public SelectionMode Mode { get; set; } = SelectionMode.Multiple;
                    public SkUiSelectionMode DrawnMode { get; set; }
                    [ObservableProperty] private Microsoft.Maui.Controls.SelectionMode _pickMode;
                    [ObservableProperty] private SelectionMode m_chipMode;
                    private SelectionMode _ignored;
                }
                public class OtherModel { public SkUiSelectionMode Mode => SkUiSelectionMode.Single; }
                public class Settings { public SelectionMode Shared { get; set; } }
                public class ListPage : SkUiCollectionView { }
                """);
            var page = Path.Combine(project.FullName, "Page.xaml");
            File.WriteAllText(page, """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                             xmlns:skui="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                             xmlns:vm="clr-namespace:App"
                             x:DataType="vm:ListModel">
                  <skui:SkUiVerticalStackLayout>
                    <skui:SkUiCollectionView SelectionMode="{Binding Mode}" />
                    <skui:SkUiPicker SelectionMode="{Binding Path=PickMode, Mode=OneWay}" />
                    <skui:SkUiPicker SelectionMode="{Binding ChipMode}" />
                    <skui:SkUiCollectionView SelectionMode="{Binding DrawnMode}" />
                    <skui:SkUiCollectionView SelectionMode="{Binding Mode, Converter={StaticResource Mine}}" />
                    <skui:SkUiCollectionView SelectionMode="Multiple" />
                    <vm:ListPage SelectionMode="{Binding Settings.Shared}" />
                    <skui:SkUiCollectionView x:DataType="vm:OtherModel" SelectionMode="{Binding Mode}" />
                  </skui:SkUiVerticalStackLayout>
                </ContentPage>
                """);

            var (exitCode, output) = Run(project.FullName);
            Assert.Equal(1, exitCode);
            var errors = output.Split('\n').Where(line => line.Contains("error:")).ToArray();
            Assert.Equal(4, errors.Length);
            Assert.Contains(errors, error => error.Contains("Page.xaml:7:") && error.Contains("--fix rewrites it"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:8:") && error.Contains("PickMode"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:9:") && error.Contains("ChipMode"));
            Assert.Contains(errors, error => error.Contains("Page.xaml:13:") && error.Contains("Settings.Shared"));

            (_, output) = Run(project.FullName, "--fix");
            Assert.Equal(4, output.Split('\n').Count(line => line.Contains("fixed:")));
            var fixedXaml = File.ReadAllText(page);
            const string converter = "Converter={x:Static skui:SkUiSelectionModeConverter.Instance}";
            Assert.Contains("<skui:SkUiCollectionView SelectionMode=\"{Binding Mode, " + converter + "}\" />", fixedXaml);
            Assert.Contains("<skui:SkUiPicker SelectionMode=\"{Binding Path=PickMode, Mode=OneWay, " + converter + "}\" />", fixedXaml);
            Assert.Contains("<skui:SkUiPicker SelectionMode=\"{Binding ChipMode, " + converter + "}\" />", fixedXaml);
            Assert.Contains("<vm:ListPage SelectionMode=\"{Binding Settings.Shared, " + converter + "}\" />", fixedXaml);
            // Drawn-typed sources, the app's own converter and plain values stay.
            Assert.Contains("SelectionMode=\"{Binding DrawnMode}\"", fixedXaml);
            Assert.Contains("SelectionMode=\"{Binding Mode, Converter={StaticResource Mine}}\"", fixedXaml);
            Assert.Contains("x:DataType=\"vm:OtherModel\" SelectionMode=\"{Binding Mode}\"", fixedXaml);
            Assert.Equal(0, Run(project.FullName).ExitCode);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    private static (int ExitCode, string Output) Run(string project, params string[] options)
    {
        return Execute(new[] { Script("skiaui-migrate", "check_xaml.py"), "--root", project }.Concat(options).Append(project));
    }

    private static (int ExitCode, string Output) Execute(IEnumerable<string> arguments, string pythonEncoding = "utf-8", string? input = null)
    {
        var start = new ProcessStartInfo("python3")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = input is not null,
            StandardOutputEncoding = System.Text.Encoding.UTF8, // the default on Windows is the console's code page
        };
        start.Environment["PYTHONIOENCODING"] = pythonEncoding;
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        if (input is not null)
        {
            using var stream = process.StandardInput.BaseStream;
            stream.Write(System.Text.Encoding.UTF8.GetBytes(input));
        }
        var output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    private static string Script(string skill, string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var script = Path.Combine(directory.FullName, "plugins", "skiaui-migration", "skills", skill, "scripts", name);
            if (File.Exists(script))
                return script;
        }
        throw new FileNotFoundException($"{name} not found above the test output folder.");
    }

    [Fact]
    public void ReportsNativeViewsInTheTemplatesOfADataGrid()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi"
                             xmlns:grid="clr-namespace:MauiSkiaUi.DataGrid;assembly=MauiSkiaUi.DataGrid">
                  <sk:SkUiContentView>
                    <grid:SkUiDataGrid>
                      <grid:SkUiDataGrid.Columns>
                        <grid:SkUiDataGridColumn>
                          <grid:SkUiDataGridColumn.CellTemplate>
                            <DataTemplate>
                              <Label />
                            </DataTemplate>
                          </grid:SkUiDataGridColumn.CellTemplate>
                          <grid:SkUiDataGridColumn.HeaderTemplate>
                            <DataTemplate>
                              <Button />
                            </DataTemplate>
                          </grid:SkUiDataGridColumn.HeaderTemplate>
                        </grid:SkUiDataGridColumn>
                      </grid:SkUiDataGrid.Columns>
                      <grid:SkUiDataGrid.LoadMoreTemplate>
                        <DataTemplate>
                          <Image />
                        </DataTemplate>
                      </grid:SkUiDataGrid.LoadMoreTemplate>
                      <grid:SkUiDataGrid.EmptyViewTemplate>
                        <DataTemplate>
                          <sk:SkUiLabel />
                        </DataTemplate>
                      </grid:SkUiDataGrid.EmptyViewTemplate>
                    </grid:SkUiDataGrid>
                  </sk:SkUiContentView>
                </ContentPage>
                """);
            var (_, output) = Run(project.FullName);
            // Not a split at the colons: a Windows path has one after its drive letter.
            Assert.Equal(["10", "15", "22"], Regex.Matches(output, @":(\d+): error:").Select(static match => match.Groups[1].Value));
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheAuditReportsAFileWhoseNameIsNotValidUnicode()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-audit");
        try
        {
            // Half a surrogate pair: Windows keeps it in the name, .NET replaces it with a valid character elsewhere.
            File.WriteAllText(Path.Combine(project.FullName, "Caf\udce9.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui">
                  <Label />
                </ContentPage>
                """); // with a view: the report does not name pages without any
            var (exitCode, output) = Execute([Script("skiaui-audit", "audit_maui_app.py"), project.FullName]);
            Assert.Equal(0, exitCode);
            Assert.Contains(OperatingSystem.IsWindows() ? @"Caf\udce9.xaml" : "Caf\uFFFD.xaml", output);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheAuditNamesTheDrawnReplacementOfADataGrid()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-audit");
        try
        {
            File.WriteAllText(Path.Combine(project.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:grid="clr-namespace:Vendor.DataGrid;assembly=Vendor.DataGrid"
                             xmlns:pad="clr-namespace:Vendor.Pad;assembly=Vendor.Pad">
                  <VerticalStackLayout>
                    <grid:VendorDataGrid />
                    <pad:SignaturePad />
                  </VerticalStackLayout>
                </ContentPage>
                """);
            // The report is UTF-8 also where Python's default is a code page without its arrows (Windows before Python 3.15).
            var (exitCode, output) = Execute([Script("skiaui-audit", "audit_maui_app.py"), project.FullName], pythonEncoding: "cp1252");
            Assert.Equal(0, exitCode);
            Assert.Contains("| Vendor.DataGrid: VendorDataGrid | 1 | SkUiDataGrid (package SkiaUi.Maui.DataGrid", output);
            Assert.Contains("| Vendor.Pad: SignaturePad | 1 | — |", output);
            Assert.Contains("| SignaturePad ×1 | VendorDataGrid ×1 → SkUiDataGrid, or native |", output); // not a blocker any more
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheLookReportIsUtf8WhateverPythonsDefaultIs()
    {
        var logs = Directory.CreateTempSubdirectory("skiaui-look");
        try
        {
            var log = Path.Combine(logs.FullName, "windows.log");
            File.WriteAllText(log, """
                [SkUiLookComparison] look=A platform=WinUI idiom=Desktop appStyles=True lookColors=True
                [SkUiLookComparison] Button: native=10x10 skiaui=10x10 same
                """);
            // A code page without the table header's delta, as on Windows before Python 3.15.
            var (exitCode, output) = Execute([Script("skiaui-look", "look_report.py"), log], pythonEncoding: "cp1252");
            Assert.Equal(0, exitCode);
            Assert.Contains("| Control | MAUI | SkiaUi | Δ width | Δ height | |", output);
            Assert.Contains("| Button | 10 × 10 | 10 × 10 | +0.0 | +0.0 |  |", output);
        }
        finally
        {
            logs.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheLookReportReadsPipedLogsAsUtf8()
    {
        // Read in the code page, the look's name is garbled, as on Windows before Python 3.15; the strict one set here even stops at "ā",
        // whose second byte it does not define, also in a line of another app.
        const string log = """
            Another app: ā
            [SkUiLookComparison] look=Mā platform=WinUI idiom=Desktop appStyles=True lookColors=True
            [SkUiLookComparison] Button: native=10x10 skiaui=10x10 same
            """;
        var (exitCode, output) = Execute([Script("skiaui-look", "look_report.py"), "-"], pythonEncoding: "cp1252", input: log);
        Assert.Equal(0, exitCode);
        Assert.Contains("### Mā on WinUI (Desktop)", output);
        Assert.Contains("1 of 1 rows match.", output);
    }

    [Fact]
    public void ReportsErrorsInFilesWhoseNamesPythonsDefaultCannotEncode()
    {
        var project = Directory.CreateTempSubdirectory("skiaui-check-xaml");
        try
        {
            var folder = project.CreateSubdirectory("Δ");
            File.WriteAllText(Path.Combine(folder.FullName, "Page.xaml"), """
                <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                             xmlns:sk="clr-namespace:MauiSkiaUi;assembly=MauiSkiaUi">
                  <sk:SkUiContentView>
                    <Label />
                  </sk:SkUiContentView>
                </ContentPage>
                """);
            var (exitCode, output) = Execute(
                [Script("skiaui-migrate", "check_xaml.py"), "--root", project.FullName, project.FullName], pythonEncoding: "cp1252");
            Assert.Equal(1, exitCode);
            Assert.Contains(Path.Combine("Δ", "Page.xaml") + ":4: error:", output);
        }
        finally
        {
            project.Delete(recursive: true);
        }
    }
}
