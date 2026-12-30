<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
$source = file_get_contents($argv[1].'/ValidationValidatorTest.php');
$declarations = '';
foreach (['testValidateActiveUrl', 'activeUrlDataProvider', 'testValidateActiveUrlWithFakedDnsLookups'] as $method) {
    if (!preg_match('/    public (?:static )?function '.$method.'\(.*?\n    \}\n/s', $source, $match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations .= $match[0];
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayActiveUrlCases extends Cases { public function assertEquals($expected, $actual) { if ($expected) $this->assertTrue($actual); else $this->assertFalse($actual); } '.$declarations.'}');
$cases = new ReplayActiveUrlCases;
$cases->method = 'testValidateActiveUrl';
foreach (ReplayActiveUrlCases::activeUrlDataProvider() as [$data, $expected]) $cases->testValidateActiveUrl($data, $expected);
$cases->method = 'testValidateActiveUrlWithFakedDnsLookups';
$cases->testValidateActiveUrlWithFakedDnsLookups();
$cases->method = 'activeUrlHostMatrix';
$translator = $cases->getIlluminateArrayTranslator();
foreach ([null, false, 123, [], '', ' ', 'example.com', 'example.com:80', '//Example.COM:80/x',
    'http:example.com', 'http:/example.com', 'http://example.com', 'http://example.com:65535', 'http://example.com:65536',
    'http://example.com:', 'http://example.com:00080', 'http://example.com:aa', 'http://example.com::80',
    'foo://bar', 'foo://example.com', 'http://0', 'http://127.0.0.1', 'http://[::1]', 'http://[::1',
    'http://foo..com', 'http://-foo.com', 'http://foo-.com', 'http://foo_bar.com', 'http://foo bar',
    'http://foo%20bar', 'http://é.com', 'http://xn--9ca.com', 'http://EXAMPLE.COM.', 'http://example.com..',
    'http://user:password@example.com/path?q=x#f', 'http://first@second@example.com',
    'file:///example.com', 'file://example.com/path', 'https://example.com/path', "http://foo\tbar.com", "http://foo\0bar.com"] as $value) {
    new RecordingValidator($translator, ['x' => $value], ['x' => 'active_url']);
    $cases->captureCurrent();
}
class QueryRecordingValidator extends RecordingValidator
{
    public array $queries = [];
    protected function getDnsRecords($hostname, $type) { $this->queries[] = $hostname; return parent::getDnsRecords($hostname, $type); }
}
foreach ($cases->rows as &$row) {
    $validator = new QueryRecordingValidator($translator, $row['input'], $row['rules']);
    if ($validator->passes() !== $row['valid']) throw new \RuntimeException('Replayed active URL result changed.');
    $row['queries'] = $validator->queries;
}
\Illuminate\Validation\Validator::flushState();
file_put_contents($argv[2], json_encode(['cases' => $cases->rows], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
