# Remove the OCR models the shipping app never loads from a publish output.
#
# The app initialises PaddleOCREngine with OCRModelConfig.Default, which
# references exactly three models (PP-OCRv6_small det/rec + PP-OCRv5 mobile
# cls) and the ppocr_keys dictionary; the engine config json keeps direction
# classification off (cls: false) so the classifier is still shipped as a
# safety net for engine upgrades. Everything else the PaddleOCRSharp package
# drops into inference/ (V5 mobile/tiny variants, the English rec model, the
# SLANet table model, their dictionaries) is dead weight for this app and is
# deleted here.
#
# The trim list was verified behaviourally: removing exactly these items from
# a real build output leaves all OCR acceptance tests passing, so the engine
# never opens them at runtime.
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File installer\trim-ocr-models.ps1 -Directory artifacts\installer\payload

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Directory
)

$ErrorActionPreference = "Stop"
$inference = Join-Path $Directory "inference"
if (-not (Test-Path $inference)) {
    throw "No inference directory under $Directory; nothing to trim."
}

# The set that must stay: fail loudly instead of shipping broken OCR when a
# PaddleOCRSharp upgrade changes the model layout.
$required = @(
    "PP-OCRv6_small_det_infer",
    "PP-OCRv6_small_rec_infer",
    "PP-OCRv5_mobile_cls_infer",
    "ppocr_keys.txt",
    "PaddleOCR.config.json"
)
foreach ($name in $required) {
    if (-not (Test-Path (Join-Path $inference $name))) {
        throw "Required OCR model '$name' is missing under $inference; the " +
              "engine layout changed - revisit this trim list before shipping."
    }
}

$unused = @(
    # V5 mobile det/rec: only OCRModelConfig.V5_CN / V5_EN load these.
    "PP-OCRv5_mobile_det_infer",
    "PP-OCRv5_mobile_rec_infer",
    "en_PP-OCRv5_mobile_rec_infer",
    # V6 tiny variants: only OCRModelConfig.V6_Tiny loads these.
    "PP-OCRv6_tiny_det_infer",
    "PP-OCRv6_tiny_rec_infer",
    # SLANet + friends: only the (unused) table/structure pipeline loads these.
    "SLANet_infer",
    "table_structure_dict_ch.txt",
    "PaddleOCRStructure.config.json",
    # English dictionary for the V5_EN rec model.
    "en_dict.txt"
)

$reclaimed = 0
foreach ($name in $unused) {
    $path = Join-Path $inference $name
    if (-not (Test-Path $path)) { continue }
    $reclaimed += (Get-ChildItem $path -Recurse -File | Measure-Object Length -Sum).Sum
    Remove-Item $path -Recurse -Force
    Write-Host "trimmed: inference/$name"
}

if ($reclaimed -gt 0) {
    Write-Host ("reclaimed: {0:N1} MB" -f ($reclaimed / 1MB))
} else {
    Write-Host "already trimmed; nothing to remove."
}
