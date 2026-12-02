param([Parameter(Mandatory=$true)][ValidatePattern('^v\d+\.\d+\.\d+$')][string]$Tag)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# The default branch contains Slot.exe only. The update tag carries a copy under
# the historical name for installed clients that still request that URL.
function GitValue([string[]]$Arguments) {
    $value = git @Arguments
    if ($LASTEXITCODE -ne 0) { throw ('git ' + ($Arguments -join ' ') + ' failed') }
    return $value
}
$source = GitValue @('rev-parse','HEAD')
$blob = GitValue @('rev-parse',($source + ':Slot.exe'))
$gitDir = GitValue @('rev-parse','--absolute-git-dir')
$index = Join-Path $gitDir ('slot-release-' + [Guid]::NewGuid().ToString('N') + '.index')
$previousIndex = $env:GIT_INDEX_FILE
try {
    $env:GIT_INDEX_FILE = $index
    GitValue @('read-tree',$source)
    GitValue @('update-index','--add','--cacheinfo',('100644,' + $blob + ',DeskLayers.exe'))
    $tree = GitValue @('write-tree')
    $commit = GitValue @('commit-tree',$tree,'-p',$source,'-m',('Legacy update URL for Slot ' + $Tag))
    GitValue @('tag','-a',$Tag,$commit,'-m',('Slot ' + $Tag))
} finally {
    $env:GIT_INDEX_FILE = $previousIndex
    if (Test-Path -LiteralPath $index) { Remove-Item -LiteralPath $index }
}
