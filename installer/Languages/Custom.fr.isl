; What Stilion's installer says beyond Inno Setup's own messages, in French. The words follow docs\glossaries\fr.json.

[CustomMessages]
; The shortcut's description: what the About box says, without its period
AppDescription=Un éditeur de code léger, rapide et accessible
; A task: the command goes on PATH, the list of folders where typed commands are found
AddToPath=Ajouter la commande stilion au PATH, pour la ligne de commande
; A task: the command below in the menu that File Explorer opens on a file or a folder
AddToExplorerMenu=Ajouter « Ouvrir avec Stilion » au menu de l’Explorateur de fichiers, pour les fichiers et les dossiers
; That command. The name Windows' own "Open with" has in each language, where there is one
OpenWithStilion=Ouvrir avec Stilion
; What File Explorer's Type column calls one file of each kind Stilion is made to open; screen readers read it
FileTypePlainText=Fichier texte
FileTypeMarkup=Fichier de balisage
FileTypeData=Fichier de paramètres ou de données
FileTypeXml=Fichier XML
FileTypeSqlAndPatches=Fichier SQL ou patch
FileTypeCSharp=Fichier source C#
FileTypeFSharpAndVisualBasic=Fichier source F# ou Visual Basic
FileTypeCAndCpp=Fichier source C ou C++
FileTypeJavaKotlinAndScala=Fichier source Java, Kotlin ou Scala
FileTypeRustAndGo=Fichier source Rust ou Go
FileTypePhp=Fichier source PHP
FileTypeWebStylesAndScripts=Feuille de style ou script web
FileTypeWebTemplates=Modèle web
FileTypeScripts=Script
FileTypeOtherLanguages=Fichier source
FileTypeOtherExtensions=Fichier de texte ou de code
; On the last page, beside Inno Setup's own "Launch Stilion": opens the page of Stilion's settings where the user chooses
; them, File Associations
ChooseFiles=Choisir les fichiers que Stilion ouvre
; Setup's message when PATH is too long or unreadable; it doesn't stop Setup
PathFailed=La commande stilion n’a pas pu être ajoutée au PATH. Tout le reste est installé.
; The uninstaller's question, answered with Yes or No; No is the default
RemoveSettings=Supprimer aussi vos paramètres ?%n%nCela supprime les paramètres de Stilion, les thèmes et les langages que vous avez importés, son journal et les modifications non enregistrées qu’il gardait pour le prochain démarrage. Vos propres fichiers restent tels quels.
