<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedTitles
{
    public static function __callStatic($method, $arguments)
    {
        $result = \Illuminate\Support\Str::$method(...$arguments);
        $GLOBALS['events'][] = ['method' => $method, 'text' => $arguments[0], 'expected' => $result];
        return $result;
    }
}
class TitleCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned title assertion failed.'); }
}
class_alias(TitleCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedTitles as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$methods = ['testStringTitle', 'testStringHeadline'];
foreach ($methods as $method) $test->$method();
$original = count($events);
$texts = ['', ' ', '0', '0_value_0', '00_value', 'FOOBar', 'ABC', 'ßeta ﬃrst', 'ǆURO and ǅURO', 'ΟΣ Σ ΟΣΟΣ', "AΣ\u{301}", "AΣ\u{301}A", "\u{345}abc", "a\u{345}BC", "can't stop", "a:b_c-d", "foo\u{a0}BAR", "foo\u{1c}BAR", '😀fooBar', 'foo 0 bar', '❤multiByte☆', 'foo-barBaz'];
foreach ([63, 64, 65, 127, 128, 129] as $length) $texts[] = str_repeat('A', $length)."Σ\u{301} word";
foreach ($texts as $text) foreach (['title', 'headline'] as $method) ObservedTitles::$method($text);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
