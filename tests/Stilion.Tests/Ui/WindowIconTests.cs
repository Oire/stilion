using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using AwesomeAssertions;
using Oire.Stilion.Ui;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The icon: its file, which <c>scripts/Build-Icon.ps1</c> makes, the built program that carries it, and the windows
/// that show it.
/// </summary>
public sealed class WindowIconTests {
    /// <summary><c>WM_GETICON</c> (<c>WinUser.h</c>): the window's icon, small or big as <c>wParam</c> says.</summary>
    private const int WmGetIcon = 0x007F;

    /// <summary>The sizes Windows shows a program's icon in, on screens from 100% to 400%.</summary>
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

    /// <summary>What comes before the list in <c>stilion.res</c>: an empty resource's header, then its own.</summary>
    private const int HeadersOfTheNamedIcon = 32 + 40;

    [Fact]
    public void TheFileHasEverySize() {
        using var file = File.OpenRead(RepositoryFolder.Combine("src", "Stilion", "Icon", "stilion.ico"));

        // Windows' own decoder, which reads each picture whole.
        IconBitmapDecoder decoder = new(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

        decoder.Frames.Select(frame => frame.PixelWidth).Should().BeEquivalentTo(Sizes);
        decoder.Frames.Should().OnlyContain(frame => frame.PixelHeight == frame.PixelWidth);
        foreach (var frame in decoder.Frames) {
            Opacity(frame, 0, 0).Should().BeLessThan(Byte.MaxValue, "the corners are round, at {0} pixels", frame.PixelWidth);
            Opacity(frame, frame.PixelWidth / 2, frame.PixelWidth / 2).Should().Be(Byte.MaxValue);
        }
    }

    // stilion.exe is what Windows, the installer's shortcut and File Explorer's menu take the icon from. The published
    // one, Test-Publish.ps1 checks.
    [Fact]
    public void TheProgramCarriesEverySize() {
        const uint asDataFile = 0x00000002;
        var module = NativeMethods.LoadLibraryEx(Path.Combine(AppContext.BaseDirectory, "stilion.exe"), 0, asDataFile);
        module.Should().NotBe(0);
        try {
            var icon = ApplicationIcon(module);

            SizesIn(icon).Should().BeEquivalentTo(Sizes);
            // stilion.res lists the same pictures under a name, for the published program (Stilion.csproj says why).
            File.ReadAllBytes(RepositoryFolder.Combine("src", "Stilion", "Icon", "stilion.res"))
                .AsSpan(HeadersOfTheNamedIcon, icon.Length).ToArray().Should().Equal(icon);
        } finally {
            NativeMethods.FreeLibrary(module);
        }
    }

    [Theory]
    [InlineData("stilion-logo")]
    [InlineData("stilion-logo-on-dark")]
    public void TheLogoHasTheIconOverTheName(string name) {
        var icon = Shapes("stilion");
        var logo = Shapes(name);

        logo.Take(icon.Count).Should().Equal(icon, "a change to the icon goes into the logos too");
        logo.Should().HaveCount(icon.Count + "Stilion".Length, "each letter is one more shape");
    }

    [Theory]
    [InlineData("stilion-icon")]
    [InlineData("stilion-logo")]
    [InlineData("stilion-logo-on-dark")]
    public void TheLargePicturesAreTransparentAround(string name) {
        using var file = File.OpenRead(RepositoryFolder.Combine("src", "Stilion", "Icon", $"{name}.png"));

        var picture = new PngBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];

        picture.PixelWidth.Should().Be(2048);
        picture.PixelHeight.Should().Be(2048);
        Opacity(picture, 0, 0).Should().Be(0);
        Opacity(picture, 1024, 1024).Should().Be(Byte.MaxValue);
    }

    [Fact]
    public Task AWindowHasTheProgramsIcon() => Gui.Run(() => {
        var window = MainWindowBuilder.Build();
        try {
            window.Icons.Select(icon => icon.Width).Should().BeEquivalentTo(WindowIcon.Sizes);
            InteropMethods.SendMessage(window.NativeHandle, WmGetIcon, 0, 0).Should().NotBe(0, "the title bar shows the small one");
            InteropMethods.SendMessage(window.NativeHandle, WmGetIcon, 1, 0).Should().NotBe(0, "Alt+Tab shows the big one");
        } finally {
            window.Destroy();
        }
    });

    /// <summary>The shapes a drawing has, in order, as they're written.</summary>
    private static List<string> Shapes(string name) => [
        .. XDocument.Load(RepositoryFolder.Combine("src", "Stilion", "Icon", $"{name}.svg")).Descendants()
            .Where(element => element.Name.LocalName is "rect" or "path" or "circle")
            .Select(element => element.ToString()),
    ];

    private static byte Opacity(BitmapFrame frame, int x, int y) {
        frame.Format.BitsPerPixel.Should().Be(32);
        var pixel = new byte[4];
        frame.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel[3];
    }

    /// <summary>The <c>RT_GROUP_ICON</c> of a program's own icon, which lists its pictures.</summary>
    private static byte[] ApplicationIcon(nint module) {
        const nint groupIcon = 14;
        const nint applicationIcon = 32512;
        var resource = NativeMethods.FindResource(module, applicationIcon, groupIcon);
        resource.Should().NotBe(0, "the program has an icon of its own");
        var group = new byte[NativeMethods.SizeofResource(module, resource)];
        Marshal.Copy(NativeMethods.LockResource(NativeMethods.LoadResource(module, resource)), group, 0, group.Length);
        return group;
    }

    /// <summary>
    /// The sizes an <c>RT_GROUP_ICON</c> lists: after a header of 6 bytes, the count in its last two, come 14 bytes
    /// for each, which start with its width, 0 for 256.
    /// </summary>
    private static IEnumerable<int> SizesIn(byte[] group) =>
        Enumerable.Range(0, BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(4)))
            .Select(index => group[6 + (14 * index)])
            .Select(width => width == 0 ? 256 : width);
}
