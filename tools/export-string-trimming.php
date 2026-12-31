<?php

namespace LaravelDotnetReference;

require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Use the pinned PHP 8.4.29 runtime.');
class InvalidTrimRange extends \RuntimeException {}
set_error_handler(static function ($severity, $message) {
    if ($severity === E_WARNING && str_contains($message, 'Invalid') && str_contains($message, "'..'-range")) throw new InvalidTrimRange($message);
    throw new \RuntimeException($message);
});
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedTrimming
{
    public static function __callStatic($method, $arguments)
    {
        $characters = $arguments[1] ?? null;
        $row = ['method' => $method, 'text' => base64_encode($arguments[0]), 'characters' => $characters === null ? null : base64_encode($characters)];
        try { $result = \Illuminate\Support\Str::$method(...$arguments); $row['expected'] = base64_encode($result); $GLOBALS['events'][] = $row; return $result; }
        catch (InvalidTrimRange $error) { $row['error'] = 'InvalidCharacterRange'; $GLOBALS['events'][] = $row; throw $error; }
    }
}
class TrimmingCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned trimming assertion failed.'); }
}
class_alias(TrimmingCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedTrimming as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$methods = ['testTrim', 'testLtrim', 'testRtrim', 'testTrimAndRtrimHandleLongInteriorWhitespaceRuns'];
foreach ($methods as $method) $test->$method();
$original = count($events);
foreach (['', ' foo bar ', "\u{200b}foo\u{feff}", "\0foo\0", " \xe9 ", "\u{a0}\xe9\u{a0}", 'é', '😀foo😀', 'abc123abc', '---foo___'] as $text) foreach ([null, '', ' ', '-_', 'a..z', '0..9', "\0..\xff", 'é', '©', '😀', '..', 'z..a'] as $characters) foreach (['trim', 'ltrim', 'rtrim'] as $method) {
    try { ObservedTrimming::$method($text, $characters); } catch (InvalidTrimRange) { }
}
for ($code = 0; $code < 256; $code++) foreach ([null, chr($code)] as $characters) foreach (['trim', 'ltrim', 'rtrim'] as $method) ObservedTrimming::$method(chr($code).'value'.chr($code), $characters);
$digest = hash_init('sha256');
$scalarCount = 0;
for ($code = 0; $code <= 0x10ffff; $code++) {
    if ($code >= 0xd800 && $code <= 0xdfff) continue;
    $text = mb_chr($code, 'UTF-8');
    hash_update($digest, \Illuminate\Support\Str::trim($text)."\0".\Illuminate\Support\Str::ltrim($text)."\0".\Illuminate\Support\Str::rtrim($text)."\0");
    $scalarCount++;
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'originalAssertions' => $original, 'scalarCount' => $scalarCount, 'sha256' => hash_final($digest), 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
