<?php

namespace LaravelDotnetReference;

require $argv[3];
if (PHP_VERSION !== '8.4.29' || PHP_INT_SIZE !== 8) throw new \RuntimeException('Regex fixtures require pinned 64-bit PHP 8.4.29.');
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
function observeRegex($operation, $pattern, $subject) {
    $diagnostics = [];
    set_error_handler(static function ($severity, $message) use (&$diagnostics) { $diagnostics[] = $message; return true; });
    try { $result = \Illuminate\Support\Str::$operation($pattern, $subject); $errorCode = preg_last_error(); }
    finally { restore_error_handler(); }
    $iterable = is_iterable($pattern);
    $patterns = $iterable ? array_values([...$pattern]) : [$pattern];
    $GLOBALS['events'][] = ['operation' => $operation, 'patterns' => array_map(static fn($value) => base64_encode((string) $value), $patterns), 'iterable' => $iterable, 'raw' => base64_encode((string) $subject), 'result' => match ($operation) { 'match' => base64_encode($result), 'matchAll' => array_map('base64_encode', $result->all()), 'isMatch' => $result }, 'errorCode' => $errorCode, 'diagnostics' => $diagnostics];
    return $result;
}
class ObservedRegex
{
    public static function match($pattern, $subject) { return observeRegex('match', $pattern, $subject); }
    public static function matchAll($pattern, $subject) { return observeRegex('matchAll', $pattern, $subject); }
    public static function isMatch($pattern, $subject) { return observeRegex('isMatch', $pattern, $subject); }
}
class RegexCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned regex equality failed.'); }
    public function assertEquals($expected, $actual) { if ($expected != $actual) throw new \RuntimeException('Pinned regex equality failed.'); }
    public function assertEmpty($actual) { if ($actual instanceof \Countable ? count($actual) !== 0 : !empty($actual)) throw new \RuntimeException('Pinned regex emptiness failed.'); }
    public function assertTrue($actual) { $this->assertSame(true, $actual); }
    public function assertFalse($actual) { $this->assertSame(false, $actual); }
}
class_alias(RegexCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedRegex as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$originalMethods = ['testMatch', 'testIsMatch'];
$originals = [];
foreach ($originalMethods as $method) {
    $events = [];
    (new \Illuminate\Tests\Support\SupportStrTest)->$method();
    $originals[] = ['method' => $method, 'events' => $events];
}
$events = [];
$patterns = ['/a/', '/(a)/', '/a(b)?/', '/(x)|(a)/', '/(a)?/', '/(a)?(b)/', '/(?<name>a)?b/', '/(?<n>a)|(?<n>b)/J', '/(?|(a)|(b))/', '/./u', '/(.)/u', '/./', '/(.)/', '/(?:)/', '/()/', '/(?=a)/', '/a*|b/', '/\K/', '/a\Kb/', '/(*CRLF)(?:)/', '/(*UTF)(?:)/', '/(*UCP)\w+/u', '/(?i)FOO/', '/[/', '', '/.*/s', '/(a)(b)?/n', '/(?<named>a)(b)?/n', '/^.*$/m', '/^a$/D', '/\p{L}+/u', '/(?P<first>a)/', '/a/q'];
foreach (['', 'a', 'b', 'ab', 'aba', 'foo bar', 'bar fun bar fly', "a\r\nb\n", 'é😀x', "a\0b", "a\xffb", "\xc3x", "\xe2\x82", 'a'.str_repeat('b', 100).'X'] as $subject)
    foreach ($patterns as $pattern)
        foreach (['match', 'matchAll', 'isMatch'] as $operation) observeRegex($operation, $pattern, $subject);
foreach (['a'.str_repeat('b', 100).'X', str_repeat('b', 100).'X'] as $subject)
    foreach (['/(*LIMIT_MATCH=10)a|((b+)+c)/', '/(*LIMIT_MATCH=10)a|(b+)+c/'] as $pattern)
        foreach (['match', 'matchAll', 'isMatch'] as $operation) observeRegex($operation, $pattern, $subject);
foreach ([[], ['/missing/', '/a/'], ['/[/', '/a/'], ['a' => '/missing/', 'b' => '/a/']] as $patterns) observeRegex('isMatch', $patterns, 'a');
for ($byte = 0; $byte < 256; $byte++)
    foreach (['/(.)/', '/(.)/u', '/(a)?/', '/b/'] as $pattern)
        foreach (['match', 'matchAll', 'isMatch'] as $operation) observeRegex($operation, $pattern, chr($byte).'ab');
$lines = array_map(static fn($row) => '    '.json_encode($row, JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR), $events);
file_put_contents($argv[2], '{"originalMethods":'.json_encode($originalMethods).',"originals":'.json_encode($originals, JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR).',"cases":['."\n".implode(",\n", $lines)."\n]}\n");
