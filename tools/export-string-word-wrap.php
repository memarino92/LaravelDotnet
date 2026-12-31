<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedWordWrap
{
    public static function wordWrap($text, $width = 75, $break = "\n", $cut = false)
    {
        $row = ['text' => $text, 'width' => $width, 'break' => $break, 'cut' => $cut];
        try { $result = \Illuminate\Support\Str::wordWrap($text, $width, $break, $cut); $row['expected'] = $result; $GLOBALS['events'][] = $row; return $result; }
        catch (\ValueError $error) { $row['error'] = 'ValueError'; $GLOBALS['events'][] = $row; throw $error; }
    }
}
class WordWrapCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned word-wrap assertion failed.'); }
}
class_alias(WordWrapCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedWordWrap as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testWordWrap();
$original = count($events);
foreach (['', 'Hello World', 'abcdefghij', '  a   b  c ', "a\nb c", "a\r\nb c", 'A😀B word', '😀😀😀😀', 'žltý kôň', "a\0b c", "a\x1ab c", 'foo<br />bar baz', 'foo xxbar baz', "\tfoo\tbar baz", "a\0\0b c", "\0\0\0 abc", "a\0\0\0", "a😀\0\0b c", "a\x1a\x1ab c", "a 😀\0 b"] as $text) foreach ([-2, 0, 1, 2, 3, 6, 20] as $width) foreach (["\n", '<br />', ' ', 'xx', '😀', "\0", "\x1a", ''] as $break) foreach ([false, true] as $cut) {
    try { ObservedWordWrap::wordWrap($text, $width, $break, $cut); } catch (\ValueError) { }
}
$seed = 0x57524150;
$tokens = ['a', 'b', ' ', "\n", "\0", '😀', "\x1a", 'xx'];
for ($sample = 0; $sample < 256; $sample++) {
    $text = '';
    for ($index = 0; $index < 16; $index++) {
        $seed = ($seed * 1664525 + 1013904223) & 0xffffffff;
        $text .= $tokens[($seed >> 16) % count($tokens)];
    }
    $width = ($sample % 7) - 1;
    $break = ["\n", 'xx', "\0", '😀'][$sample % 4];
    try { ObservedWordWrap::wordWrap($text, $width, $break, (bool) ($sample % 2)); } catch (\ValueError) { }
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => ['testWordWrap'], 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
