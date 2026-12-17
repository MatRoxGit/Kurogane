<#
    KUROGANE - publication des deux executables

    kurogane.exe  : sous-systeme console. Toutes les commandes, sortie
                    dans le terminal, PowerShell attend sa fin.

    kuroganew.exe : sous-systeme graphique, meme code, meme version.
                    Pour les commandes lancees par le shell - un
                    double-clic sur un dossier - ou Windows creerait
                    sinon une console que personne n'a demandee.

    C'est la separation que Python retient depuis vingt ans entre
    python.exe et pythonw.exe, et pour la meme raison : le sous-systeme
    se decide a la compilation, pas a l'execution.

    Les deux viennent du meme .csproj : MSBuild accepte de surcharger
    OutputType et AssemblyName en ligne de commande. Un second projet
    aurait duplique les sources et les liaisons XAML pour rien.
#>

$ErrorActionPreference = 'Stop'

$projet  = Join-Path $PSScriptRoot 'src\Kurogane\Kurogane.csproj'
$source  = Join-Path $PSScriptRoot 'src\Kurogane'
$sortie  = Join-Path $PSScriptRoot 'dist'

$commun = @(
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-p:PublishSingleFile=true'
)

function Vider($chemin) {
    Remove-Item $chemin -Recurse -Force -ErrorAction SilentlyContinue
}

# Le SDK n'exclut des sources que le dossier intermediaire qu'on lui
# DECLARE. Tout autre dossier de compilation laisse dans le projet - dont
# les obj-w\ et bin-w\ d'une version precedente de ce script - voit ses
# fichiers generes recompiles comme des sources, et chaque membre XAML se
# retrouve defini deux fois.
Vider (Join-Path $source 'obj-w')
Vider (Join-Path $source 'bin-w')
Vider (Join-Path $source 'obj')

Write-Host ''
Write-Host '== kurogane.exe (console) ==' -ForegroundColor DarkCyan

dotnet publish $projet @commun -o $sortie
if ($LASTEXITCODE -ne 0) { throw 'Publication console echouee.' }

Write-Host ''
Write-Host '== kuroganew.exe (fenetre) ==' -ForegroundColor DarkCyan

# Vide entre les deux : deux sous-systemes dans le meme dossier
# intermediaire laissent des restes d'une compilation a l'autre.
Vider (Join-Path $source 'obj')

dotnet publish $projet @commun `
    -p:OutputType=WinExe `
    -p:AssemblyName=kuroganew `
    -o $sortie

if ($LASTEXITCODE -ne 0) { throw 'Publication fenetree echouee.' }

# Laisser obj\ dans l'etat de la compilation fenetree ferait repartir de
# zero la prochaine compilation ordinaire, sans qu'on comprenne pourquoi.
Vider (Join-Path $source 'obj')

# Le theme et les ressources accompagnent les executables.
#
# Ils ne l'ont pas toujours fait, et le 17 decembre ca s'est paye : un
# reglage ajoute au theme etait invisible sur la machine d'essai, parce
# que seuls les .exe y avaient ete copies. Le registre stocke le chemin
# du theme, pas son contenu, donc rien ne signalait l'ecart - l'outil
# repondait simplement "non concerne par ce theme".
#
# dist\ doit donc etre deployable tel quel : c'est aussi ce dont
# l'empaquetage aura besoin.
foreach ($dossier in @('themes', 'assets')) {
    $de   = Join-Path $PSScriptRoot $dossier
    $vers = Join-Path $sortie $dossier

    if (-not (Test-Path $de)) { continue }

    Vider $vers
    Copy-Item $de $vers -Recurse -Force
}

Write-Host ''
Get-ChildItem $sortie -Filter 'kurogane*.exe' |
    Select-Object Name, @{N = 'Mo'; E = { [math]::Round($_.Length / 1MB, 1) } } |
    Format-Table -AutoSize

Write-Host "Tout est dans $sortie - executables, themes et assets." -ForegroundColor Green
Write-Host "Copie ce dossier entier sur la machine cible." -ForegroundColor DarkGray
