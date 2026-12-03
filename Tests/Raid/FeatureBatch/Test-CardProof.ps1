param([Parameter(Mandatory)][string]$Fixture)
$ErrorActionPreference = 'Stop'
$file = (Resolve-Path -LiteralPath $Fixture).Path
$type = [Reflection.Assembly]::LoadFrom($file).GetType('PortBaseline.DevCardProof',$true)
$parse = $type.GetMethod('Parse',[Reflection.BindingFlags]'Static,NonPublic')
$matchesFile = $type.GetMethod('MatchesInstalled',[Reflection.BindingFlags]'Static,NonPublic')
$digest = (Get-FileHash -LiteralPath $file).Hash
$run = [Guid]::NewGuid().ToString('N')
$session = [Guid]::NewGuid().ToString('N')
$valid = @{run=$run;session=$session;candidate=$digest;episode=2;card=7;variant='lane';
    subject='pmc';hostile='opponent';confirmedThrough=15.3;proofs=@('G04/own-object-reaction')}

function Test-Receipt([hashtable]$values,[bool]$expected) {
    $argsForParser = [object[]]@((ConvertTo-Json -Compress -Depth 4 -InputObject $values).PSObject.BaseObject,$run,$session,$digest,
        [int]2,[int]7,'lane','pmc','opponent',[float]14,[float]16)
    if (($null -ne $parse.Invoke($null,$argsForParser)) -ne $expected) {
        throw "Unexpected card proof result for $(ConvertTo-Json -Compress $values)"
    }
}

if (!$matchesFile.Invoke($null,[object[]]@($digest,$file)) -or
    $matchesFile.Invoke($null,[object[]]@(('0'*64),$file))) { throw 'Installed binary identity check failed' }
Test-Receipt $valid $true
$invalid = @(
    @{run=$session}, @{session=$run}, @{candidate=('0'*64)}, @{episode=1}, @{card=6}, @{variant='other'},
    @{subject='other'}, @{hostile='pmc'}, @{confirmedThrough=13.99}, @{confirmedThrough=16.01},
    @{confirmedThrough='15'}, @{episode='2'}, @{proofs=@()}, @{proofs=@('')}, @{proofs=@('case','case')},
    @{proofs=@(100)}, @{proofs="G04"}
)
foreach ($change in $invalid) {
    $case = $valid.Clone()
    foreach ($key in $change.Keys) { $case[$key] = $change[$key] }
    Test-Receipt $case $false
}
foreach ($key in $valid.Keys) {
    $case = $valid.Clone()
    $case.Remove($key)
    Test-Receipt $case $false
}
Write-Output ("{0} card-proof checks passed" -f (3+$invalid.Count+$valid.Count))
