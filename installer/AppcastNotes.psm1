# The release notes of an appcast, in every interface language. NetSparkle's generator puts the English ones in the
# item's <description>; this adds each translation beside it, as <oire:notes xml:lang="de">, and signs the appcast
# again, since its signature covers the file's bytes. Stilion reads them through LocalizedAppCastGenerator.
# From SIC!'s (https://github.com/Oire/sic).

# The same as LocalizedAppCastGenerator.NotesNamespace (AppcastScriptTests compares them).
$notesNamespace = "https://stilion.oire.dev/xml-namespaces/appcast"

function Get-ReleaseNotes {
    <#
    .SYNOPSIS
    The notes for a version, each language's text by its code, "en" first. Throws, naming every file at fault, when
    one is missing or empty.
    .DESCRIPTION
    English is <version>.md, and the translations are <language>.md in the folder of the same name. The version is
    the whole one (1.0.0.250) if it has a file of its own, or else its first three numbers (1.0.0).
    #>
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][version]$Version,
        # The languages besides English.
        [Parameter(Mandatory)][string[]]$Languages
    )
    $name = (Test-Path -LiteralPath (Join-Path $Path "$Version.md") -PathType Leaf) ? "$Version" : $Version.ToString(3)
    $files = [ordered]@{ en = Join-Path $Path "$name.md" }
    foreach ($language in $Languages) { $files[$language] = Join-Path $Path $name "$language.md" }

    $notes = [ordered]@{}
    $missing = @()
    foreach ($language in $files.Keys) {
        $file = $files[$language]
        $text = (Test-Path -LiteralPath $file -PathType Leaf) ? (Get-Content -LiteralPath $file -Raw -Encoding utf8) : ""
        if ([string]::IsNullOrWhiteSpace($text)) {
            $missing += $file
        } else {
            $notes[$language] = $text.Replace("`r`n", "`n").Trim()
        }
    }
    if ($missing.Count -gt 0) { throw "Release notes are missing or empty:`n$($missing -join "`n")" }
    $notes
}

function Add-ReleaseNotes {
    <#
    .SYNOPSIS
    Adds every translation to the only item of an appcast, and checks that all of them, and the English notes, are
    in the file it wrote.
    #>
    param(
        [Parameter(Mandatory)][string]$Appcast,
        # What Get-ReleaseNotes gave.
        [Parameter(Mandatory)][Collections.IDictionary]$Notes
    )
    $document = [xml]::new()
    $document.PreserveWhitespace = $true
    $document.Load($Appcast)
    $items = @($document.SelectNodes("/rss/channel/item"))
    if ($items.Count -ne 1) { throw "$Appcast has $($items.Count) items, not one." }

    foreach ($language in $Notes.Keys | Where-Object { $_ -ne "en" }) {
        $element = $document.CreateElement("oire", "notes", $notesNamespace)
        $null = $element.SetAttribute("lang", "http://www.w3.org/XML/1998/namespace", $language)
        # A CDATA section can't hold "]]>", which is split between two.
        foreach ($part in $Notes[$language].Replace("]]>", "]]`0>").Split([char]0)) {
            $null = $element.AppendChild($document.CreateCDataSection($part))
        }
        $null = $items[0].AppendChild($element)
    }

    $settings = [Xml.XmlWriterSettings]::new()
    $settings.Encoding = [Text.UTF8Encoding]::new($false)
    $settings.NewLineHandling = "None"
    $writer = [Xml.XmlWriter]::Create($Appcast, $settings)
    try { $document.Save($writer) } finally { $writer.Dispose() }

    $written = [xml]::new()
    $written.Load($Appcast)
    $names = [Xml.XmlNamespaceManager]::new($written.NameTable)
    $names.AddNamespace("oire", $notesNamespace)
    foreach ($language in $Notes.Keys) {
        $element = $language -eq "en" ? "description" : "oire:notes[@xml:lang='$language']"
        $found = $written.SelectSingleNode("/rss/channel/item/$element", $names)
        if (-not $found -or $found.InnerText.Replace("`r`n", "`n") -cne $Notes[$language]) {
            throw "The release notes in '$language' aren't in $Appcast as they were written."
        }
    }
}

function Get-FileSignature {
    <#
    .SYNOPSIS
    The Ed25519 signature of a file, with the pair in a folder, checked with its public half.
    #>
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$KeyPath
    )
    $said = (netsparkle-generate-appcast --generate-signature $Path --key-path $KeyPath 2>&1) -join "`n"
    if ($said -notmatch '(?m)^Signature: (\S+)\s*$') { throw "$Path couldn't be signed:`n$said" }
    $signature = $Matches[1]
    # It exits with 0 whatever it found: only its words tell.
    $said = (netsparkle-generate-appcast --verify $Path --signature $signature --key-path $KeyPath 2>&1) -join "`n"
    if ($said -cnotmatch '(?m)^Signature valid\s*$') {
        throw "The signature of $Path isn't valid. The two halves in $KeyPath may be of different pairs."
    }
    $signature
}

function Update-AppcastSignature {
    <#
    .SYNOPSIS
    Signs an appcast as it is now, into the file of the same name with .signature after it.
    #>
    param(
        [Parameter(Mandatory)][string]$Appcast,
        [Parameter(Mandatory)][string]$KeyPath
    )
    [IO.File]::WriteAllText("$Appcast.signature", (Get-FileSignature $Appcast $KeyPath))
}

Export-ModuleMember -Function Get-ReleaseNotes, Add-ReleaseNotes, Get-FileSignature, Update-AppcastSignature
