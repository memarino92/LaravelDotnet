#requires -Version 7.3
function Assert-LaravelTestReport {
    param([Parameter(Mandatory)][string] $Path)
    $ErrorActionPreference = 'Stop'
    $namespace = 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'
    $settings = [Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $settings.IgnoreWhitespace = $true
    $settings.CloseInput = $true
    $reader = [Xml.XmlReader]::Create($Path, $settings)
    try {
        if ($reader.MoveToContent() -ne [Xml.XmlNodeType]::Element -or $reader.LocalName -cne 'TestRun' -or $reader.NamespaceURI -cne $namespace) { throw "Invalid test report root: $Path" }
        [long]$results = 0; $resultSections = 0; $summaries = 0; $counters = 0; $totals = @{}
        $advance = $true
        while (!$reader.EOF) {
            if ($advance -and !$reader.Read()) { break }
            $advance = $true
            if ($reader.NodeType -ne [Xml.XmlNodeType]::Element -or $reader.Depth -ne 1 -or $reader.NamespaceURI -cne $namespace) { continue }
            if ($reader.LocalName -ceq 'Results') {
                $resultSections++
                $section = $reader.ReadSubtree()
                try {
                    $advanceResult = $true
                    while (!$section.EOF) {
                        if ($advanceResult -and !$section.Read()) { break }
                        $advanceResult = $true
                        if ($section.NodeType -eq [Xml.XmlNodeType]::Element -and $section.Depth -eq 1 -and $section.LocalName -ceq 'UnitTestResult' -and $section.NamespaceURI -ceq $namespace) {
                            if ($section.GetAttribute('outcome') -cne 'Passed') { throw "Test report contains a failed, skipped or incomplete result: $Path" }
                            $results++
                            $section.Skip()
                            $advanceResult = $false
                        }
                    }
                } finally { $section.Dispose() }
            } elseif ($reader.LocalName -ceq 'ResultSummary') {
                $summaries++
                if ($reader.GetAttribute('outcome') -cne 'Completed') { throw "Test verification did not complete successfully: $Path" }
                $section = $reader.ReadSubtree()
                try {
                    while ($section.Read()) {
                        if ($section.NodeType -ne [Xml.XmlNodeType]::Element -or $section.NamespaceURI -cne $namespace) { continue }
                        if ($section.Depth -eq 1 -and $section.LocalName -ceq 'Counters') {
                            $counters++
                            foreach ($name in @('total', 'executed', 'passed', 'failed', 'error', 'timeout', 'aborted', 'inconclusive', 'passedButRunAborted', 'notRunnable', 'notExecuted', 'disconnected', 'warning', 'inProgress', 'pending')) {
                                $text = $section.GetAttribute($name)
                                if ($null -eq $text -and $name -cnotin @('total', 'executed', 'passed', 'failed')) { continue }
                                [long]$number = 0
                                if (![long]::TryParse($text, [Globalization.NumberStyles]::None, [Globalization.CultureInfo]::InvariantCulture, [ref]$number)) { throw "Invalid or missing test counter [$name]: $Path" }
                                $totals[$name] = $number
                                if ($name -cnotin @('total', 'executed', 'passed') -and $number -ne 0) { throw "Test counter [$name] is not zero: $Path" }
                            }
                        } elseif ($section.LocalName -ceq 'RunInfo' -and $section.GetAttribute('outcome') -ceq 'Error') { throw "Test runner reported an error: $Path" }
                    }
                } finally { $section.Dispose() }
            } else { $reader.Skip(); $advance = $false }
        }
        if ($resultSections -ne 1 -or $summaries -ne 1 -or $counters -ne 1 -or $results -le 0 -or $totals.total -ne $results -or $totals.executed -ne $results -or $totals.passed -ne $results) { throw "Test results and completed counters do not agree: $Path" }
        [pscustomobject]@{ Path = $Path; Passed = $results; Executed = $totals.executed }
    } finally { $reader.Dispose() }
}
