; What Stilion's installer says beyond Inno Setup's own messages, in English. The words follow docs\glossaries\en.json.

[CustomMessages]
; The shortcut's description: what the About box says, without its period
AppDescription=A light, fast, accessible code editor
; A task: the command goes on PATH, the list of folders where typed commands are found
AddToPath=Add the stilion command to PATH, for the command line
; A task: the command below in the menu that File Explorer opens on a file or a folder
AddToExplorerMenu=Add "Open with Stilion" to File Explorer's menu for files and folders
; That command. The name Windows' own "Open with" has in each language, where there is one
OpenWithStilion=Open with Stilion
; What File Explorer's Type column calls one file of each kind Stilion is made to open; screen readers read it
FileTypePlainText=Text file
FileTypeMarkup=Markup file
FileTypeData=Settings or data file
FileTypeXml=XML file
FileTypeSqlAndPatches=SQL or patch file
FileTypeCSharp=C# source file
FileTypeFSharpAndVisualBasic=F# or Visual Basic source file
FileTypeCAndCpp=C or C++ source file
FileTypeJavaKotlinAndScala=Java, Kotlin or Scala source file
FileTypeRustAndGo=Rust or Go source file
FileTypePhp=PHP source file
FileTypeWebStylesAndScripts=Web style sheet or script
FileTypeWebTemplates=Web template
FileTypeScripts=Script
FileTypeOtherLanguages=Source file
FileTypeOtherExtensions=Text or code file
; On the last page, beside Inno Setup's own "Launch Stilion": opens the page of Stilion's settings where the user chooses
; them, File Associations
ChooseFiles=Choose which files Stilion opens
; Setup's message when PATH is too long or unreadable; it doesn't stop Setup
PathFailed=Setup couldn't add the stilion command to PATH. Everything else is installed.
; The uninstaller's question, answered with Yes or No; No is the default
RemoveSettings=Remove your settings too?%n%nThis deletes Stilion's settings, the themes and languages you imported, its log, and the unsaved changes it kept for the next start. Your own files stay as they are.
