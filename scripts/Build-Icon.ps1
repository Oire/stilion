# Builds Stilion's icon and logo in src/Stilion/Icon from the drawings beside them, which docs/architecture/icon.md
# describes: stilion.ico, stilion.res, which names it, and the large pictures stilion-icon.png, stilion-logo.png and
# stilion-logo-on-dark.png.
#
#   ./scripts/Build-Icon.ps1                      after a change to a drawing
#   ./scripts/Build-Icon.ps1 -PngFolder <folder>  also each size of the icon as a PNG file, to look at
#
# stilion-<size>.svg is the drawing for that size, and stilion.svg the one for every other size.
# WPF, which PowerShell has on Windows, draws them, so there is nothing to install. The script knows only what the
# drawings use: rect, circle, path and g, with fill and a transform of "translate(x y)", "scale(factor)" and
# "rotate(angle x y)", in any order. It stops at anything else rather than leave it out.
[CmdletBinding(PositionalBinding = $false)]
param(
    [string]$PngFolder,
    # Where the drawings are and the icon goes, when it isn't Stilion's, as for a trial.
    [string]$Folder
)
$ErrorActionPreference = "Stop"
if (-not $Folder) { $Folder = Join-Path (Split-Path $PSScriptRoot -Parent) "src/Stilion/Icon" }
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
# From this size on the icon holds PNG files, which are much smaller; below it bitmaps, which everything reads.
$firstPngSize = 64
Add-Type -AssemblyName PresentationCore, WindowsBase

$known = @{
    svg = "viewBox"
    g = "transform"
    rect = "x", "y", "width", "height", "rx", "fill"
    circle = "cx", "cy", "r", "fill"
    path = "d", "fill"
}

function Get-Number([Xml.XmlElement]$Element, [string]$Name) {
    $value = $Element.GetAttribute($Name)
    if ($value) { [double]::Parse($value, [cultureinfo]::InvariantCulture) } else { 0.0 }
}

function Get-Transform([string]$Text) {
    $transform = [Windows.Media.TransformGroup]::new()
    foreach ($part in $Text -split '(?<=\)) ') {
        if ($part -notmatch '^(\w+)\(([-.\d ]+)\)$') { throw "The script can't do $part." }
        $name = $Matches[1]
        $numbers = @($Matches[2] -split " " | ForEach-Object { [double]::Parse($_, [cultureinfo]::InvariantCulture) })
        # WPF does the first of a group first, SVG the last.
        $transform.Children.Insert(0, $(switch ("$name $($numbers.Count)") {
            "translate 2" { [Windows.Media.TranslateTransform]::new($numbers[0], $numbers[1]) }
            "scale 1" { [Windows.Media.ScaleTransform]::new($numbers[0], $numbers[0]) }
            "rotate 3" { [Windows.Media.RotateTransform]::new($numbers[0], $numbers[1], $numbers[2]) }
            default { throw "The script can't do $part." }
        }))
    }
    $transform
}

function Add-Shape([Windows.Media.DrawingContext]$Context, [Xml.XmlElement]$Element) {
    $name = $Element.LocalName
    if ($name -in "title", "desc") { return }
    if (-not $known.ContainsKey($name)) { throw "The script can't draw <$name>." }
    $unknown = @($Element.Attributes.Name | Where-Object { $_ -notin $known[$name] -and $_ -ne "xmlns" })
    if ($unknown.Count -gt 0) { throw "The script doesn't know $($unknown -join ', ') on <$name>." }

    if ($name -in "svg", "g") {
        $transform = $Element.GetAttribute("transform")
        if ($transform) {
            $Context.PushTransform((Get-Transform $transform))
        }
        foreach ($child in $Element.SelectNodes("*")) { Add-Shape $Context $child }
        if ($transform) { $Context.Pop() }
        return
    }

    # As in SVG, a shape with no fill of its own is black: here that is a mistake.
    if (-not $Element.GetAttribute("fill")) { throw "A <$name> has no fill." }
    $fill = [Windows.Media.SolidColorBrush]::new(
        [Windows.Media.ColorConverter]::ConvertFromString($Element.GetAttribute("fill")))
    switch ($name) {
        "rect" {
            $rectangle = [Windows.Rect]::new((Get-Number $Element "x"), (Get-Number $Element "y"),
                (Get-Number $Element "width"), (Get-Number $Element "height"))
            $radius = Get-Number $Element "rx"
            $Context.DrawRoundedRectangle($fill, $null, $rectangle, $radius, $radius)
        }
        "circle" {
            $center = [Windows.Point]::new((Get-Number $Element "cx"), (Get-Number $Element "cy"))
            $radius = Get-Number $Element "r"
            $Context.DrawEllipse($fill, $null, $center, $radius, $radius)
        }
        "path" {
            # Where parts of a letter overlap, SVG fills them, and WPF would leave a hole.
            $geometry = [Windows.Media.Geometry]::Parse($Element.GetAttribute("d")).Clone()
            $geometry.FillRule = "Nonzero"
            $Context.DrawGeometry($fill, $null, $geometry)
        }
    }
}

# A drawing as a square picture of so many pixels, with a transparent margin of so many on each side.
function New-Picture([string]$File, [int]$Size, [int]$Margin = 0) {
    $drawing = ([xml](Get-Content $File -Raw)).DocumentElement
    if ($drawing.GetAttribute("viewBox") -notmatch '^0 0 (\d+) \1$') { throw "$File isn't a square from 0 0." }
    $scale = ($Size - 2 * $Margin) / [double]$Matches[1]

    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $context.PushTransform([Windows.Media.TranslateTransform]::new($Margin, $Margin))
    $context.PushTransform([Windows.Media.ScaleTransform]::new($scale, $scale))
    Add-Shape $context $drawing
    $context.Close()
    $picture = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size, $Size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $picture.Render($visual)
    # An icon's colors aren't multiplied by its opacity, as the ones drawn are.
    [Windows.Media.Imaging.FormatConvertedBitmap]::new($picture, [Windows.Media.PixelFormats]::Bgra32, $null, 0)
}

function ConvertTo-Png([Windows.Media.Imaging.BitmapSource]$Picture) {
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($Picture))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    , $stream.ToArray()
}

# A bitmap as an icon holds it: a BITMAPINFOHEADER that says twice the height, the rows from the bottom up, then the
# mask of one bit a pixel, each row filled up to 32 bits, for what doesn't know opacity.
function ConvertTo-IconBitmap([Windows.Media.Imaging.BitmapSource]$Picture) {
    $size = $Picture.PixelWidth
    $pixels = [byte[]]::new($size * $size * 4)
    $Picture.CopyPixels($pixels, $size * 4, 0)
    $stream = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($stream)
    $writer.Write([int]40)
    $writer.Write([int]$size)
    $writer.Write([int]($size * 2))
    $writer.Write([int16]1)
    $writer.Write([int16]32)
    foreach ($zero in 1..6) { $writer.Write([int]0) }
    for ($row = $size - 1; $row -ge 0; $row--) { $writer.Write($pixels, $row * $size * 4, $size * 4) }
    for ($row = $size - 1; $row -ge 0; $row--) {
        $mask = [byte[]]::new([math]::Ceiling($size / 32) * 4)
        for ($column = 0; $column -lt $size; $column++) {
            if ($pixels[($row * $size + $column) * 4 + 3] -lt 128) {
                $mask[$column -shr 3] = $mask[$column -shr 3] -bor (0x80 -shr ($column -band 7))
            }
        }
        $writer.Write($mask)
    }
    , $stream.ToArray()
}

if ($PngFolder) { New-Item -ItemType Directory -Force $PngFolder | Out-Null }
$images = foreach ($size in $sizes) {
    $file = Join-Path $Folder "stilion-$size.svg"
    if (-not (Test-Path $file)) { $file = Join-Path $Folder "stilion.svg" }
    $picture = New-Picture $file $size
    $png = ConvertTo-Png $picture
    if ($PngFolder) { [IO.File]::WriteAllBytes((Join-Path (Resolve-Path $PngFolder) "stilion-$size.png"), $png) }
    [pscustomobject]@{ Size = $size; Bytes = if ($size -ge $firstPngSize) { $png } else { ConvertTo-IconBitmap $picture } }
}

# The icon file: a header, an entry of 16 bytes for each picture, then the pictures.
$stream = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($stream)
$writer.Write([int16]0)
$writer.Write([int16]1)
$writer.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($image in $images) {
    # A side of 256 is written 0.
    $writer.Write([byte]($image.Size % 256))
    $writer.Write([byte]($image.Size % 256))
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]32)
    $writer.Write([int]$image.Bytes.Length)
    $writer.Write([int]$offset)
    $offset += $image.Bytes.Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image.Bytes) }
$icon = Join-Path $Folder "stilion.ico"
[IO.File]::WriteAllBytes($icon, $stream.ToArray())

# The Win32 resource that has Windows take this icon for the published program's, and not wxWidgets' (Stilion.csproj
# says why): the list of its pictures again, under a name that comes first. The pictures are those the compiler puts
# in the program, numbered from 1 in the icon's order.
$group = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($group)
$writer.Write([int16]0)
$writer.Write([int16]1)
$writer.Write([int16]$images.Count)
$number = 1
foreach ($image in $images) {
    $writer.Write([byte]($image.Size % 256))
    $writer.Write([byte]($image.Size % 256))
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]32)
    $writer.Write([int]$image.Bytes.Length)
    $writer.Write([int16]$number++)
}
$resources = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($resources)
# An empty resource starts the file: no data, a header of 32 bytes, kind 0 and name 0.
foreach ($value in 0, 32, 0xFFFF, 0xFFFF, 0, 0, 0, 0) { $writer.Write([int]$value) }
# The list: how long it and its header are, its kind (14, RT_GROUP_ICON), its name filled up to 32 bits, then a
# version, how it may be loaded, as rc.exe writes it, no language, and two versions more.
$writer.Write([int]$group.Length)
$writer.Write([int]40)
$writer.Write([int]((14 -shl 16) -bor 0xFFFF))
$writer.Write([Text.Encoding]::Unicode.GetBytes("AAAA`0`0"))
$writer.Write([int]0)
$writer.Write([int16]0x1030)
$writer.Write([int16]0)
$writer.Write([int]0)
$writer.Write([int]0)
$writer.Write($group.ToArray())
while ($resources.Length % 4 -ne 0) { $writer.Write([byte]0) }
[IO.File]::WriteAllBytes((Join-Path $Folder "stilion.res"), $resources.ToArray())
# The large pictures, for pages and stores. The icon has the margin Oire's other icons have.
$largeSize = 2048
$large = [ordered]@{ "stilion-icon" = "stilion.svg"; "stilion-logo" = "stilion-logo.svg"
    "stilion-logo-on-dark" = "stilion-logo-on-dark.svg" }
foreach ($name in $large.Keys) {
    $file = Join-Path $Folder $large[$name]
    # A trial's folder may have the icon alone.
    if ($PSBoundParameters.ContainsKey("Folder") -and -not (Test-Path $file)) { continue }
    $picture = New-Picture $file $largeSize ($name -eq "stilion-icon" ? 128 : 0)
    [IO.File]::WriteAllBytes((Join-Path $Folder "$name.png"), (ConvertTo-Png $picture))
}

Write-Host "$icon has $($images.Count) sizes ($($sizes -join ', ')), $([math]::Round($stream.Length / 1KB)) KB."
