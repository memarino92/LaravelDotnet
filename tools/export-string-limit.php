<?php

namespace LaravelDotnetReference;

require $argv[3];
$diagnostics = 0;
set_error_handler(static function ($severity, $message) use (&$diagnostics) {
    if ($severity === E_DEPRECATED && str_contains($message, 'mb_strimwidth') && str_contains($message, 'negative')) { $diagnostics++; return true; }
    throw new \RuntimeException($message);
});
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedLimit
{
    public static function limit($text, $limit = 100, $end = '...', $preserveWords = false)
    {
        $row = ['text' => $text, 'limit' => $limit, 'end' => $end, 'preserveWords' => $preserveWords];
        try { $result = \Illuminate\Support\Str::limit($text, $limit, $end, $preserveWords); $row['expected'] = $result; $GLOBALS['events'][] = $row; return $result; }
        catch (\ValueError $error) { $row['error'] = 'ValueError'; $GLOBALS['events'][] = $row; throw $error; }
    }
}
class LimitCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned limit assertion failed.'); }
}
class_alias(LimitCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedLimit as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testLimit();
$original = count($events);
$texts = ['', 'abc', '这是一段中文', 'A😀Ｂword', "a\u{301}bc", 'foo bar baz', "  foo  bar  ", "foo\n\rbar\nend", "foo\tbar\fend", "foo\u{a0}bar end", "foo\0bar end", '<b>foo</b> bar baz', '<a title=">">foo</a> bar', '<a title="<b>">foo</a> bar', 'a<!-- >x -->b long end', '<!DOCTYPE html>foo bar', '<?php echo "?>"; ?>foo bar', 'prefix<?xml x>foo bar', '<?xml x>foo bar', '2 < 3 and 4 > 1', 'a <broken', '<a<b>foo>bar end', '<a<!--x-->y>z longer', 'x<![CDATA[abc]]>foo bar', 'a > b and c', 'a < b and c', 'a<3>b long end', '<b>word</b>', 'first&copy; word', '<!--never closes word'];
foreach ($texts as $text) foreach ([-1000, -3, -1, 0, 1, 2, 4, 6, 7, 8, 10, 100] as $limit) foreach (['...', ''] as $end) foreach ([false, true] as $words) {
    try { ObservedLimit::limit($text, $limit, $end, $words); } catch (\ValueError) { }
}
$markup = [];
$tokens = ['a', '<', '>', ' ', '"', "'", '<b>', '</b>', '<!--', '-->', '<?', '?>', '(', ')', '<!', '--', 'DOCTYPE', 'xml', "\0", '\\'];
foreach ($tokens as $first) foreach ($tokens as $second) foreach (['text', '"', '>'] as $third) {
    $text = 'x'.$first.$second.$third.'y';
    $markup[] = ['text' => $text, 'expected' => strip_tags($text)];
}
$seed = 0x4c415241;
for ($sample = 0; $sample < 512; $sample++) {
    $seed = ($seed * 1664525 + 1013904223) & 0xffffffff;
    $length = 5 + (($seed >> 16) % 28);
    $text = 'prefix';
    for ($position = 0; $position < $length; $position++) {
        $seed = ($seed * 1664525 + 1013904223) & 0xffffffff;
        $text .= $tokens[($seed >> 16) % count($tokens)];
    }
    $text .= 'suffix';
    $markup[] = ['text' => $text, 'expected' => strip_tags($text)];
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => ['testLimit'], 'originalAssertions' => $original, 'negativeWidthDiagnostics' => $diagnostics, 'cases' => $events, 'markup' => $markup], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
