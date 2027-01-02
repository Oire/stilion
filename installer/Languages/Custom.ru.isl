; What Stilion's installer says beyond Inno Setup's own messages, in Russian. The words follow docs\glossaries\ru.json.

[CustomMessages]
; The shortcut's description: what the About box says, without its period
AppDescription=Лёгкий, быстрый и доступный редактор кода
; A task: the command goes on PATH, the list of folders where typed commands are found
AddToPath=Добавить команду stilion в PATH, для командной строки
; A task: the command below in the menu that File Explorer opens on a file or a folder
AddToExplorerMenu=Добавить «Открыть с помощью Stilion» в меню Проводника Windows для файлов и папок
; That command. The name Windows' own "Open with" has in each language, where there is one
OpenWithStilion=Открыть с помощью Stilion
; What File Explorer's Type column calls one file of each kind Stilion is made to open; screen readers read it
FileTypePlainText=Текстовый файл
FileTypeMarkup=Файл разметки
FileTypeData=Файл настроек или данных
FileTypeXml=Файл XML
FileTypeSqlAndPatches=Файл SQL или патч
FileTypeCSharp=Исходный файл C#
FileTypeFSharpAndVisualBasic=Исходный файл F# или Visual Basic
FileTypeCAndCpp=Исходный файл C или C++
FileTypeJavaKotlinAndScala=Исходный файл Java, Kotlin или Scala
FileTypeRustAndGo=Исходный файл Rust или Go
FileTypePhp=Исходный файл PHP
FileTypeWebStylesAndScripts=Таблица стилей или скрипт для веба
FileTypeWebTemplates=Веб-шаблон
FileTypeScripts=Скрипт
FileTypeOtherLanguages=Исходный файл
FileTypeOtherExtensions=Файл с текстом или кодом
; On the last page, beside Inno Setup's own "Launch Stilion": opens the page of Stilion's settings where the user chooses
; them, File Associations
ChooseFiles=Выбрать, какие файлы открывает Stilion
; Setup's message when PATH is too long or unreadable; it doesn't stop Setup
PathFailed=Не удалось добавить команду stilion в PATH. Всё остальное установлено.
; The uninstaller's question, answered with Yes or No; No is the default
RemoveSettings=Удалить также настройки?%n%nБудут удалены настройки Stilion, импортированные темы и языки программирования, журнал и несохранённые изменения, которые Stilion хранит до следующего запуска. Сами файлы останутся как есть.
