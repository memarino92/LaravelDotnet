<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedStr
{
    public static function __callStatic($method, $arguments)
    {
        $result = \Illuminate\Support\Str::$method(...$arguments);
        $GLOBALS['events'][] = ['method' => $method, 'text' => $arguments[0], 'expected' => $result];
        return $result;
    }
}
class CasingCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned casing assertion failed.'); }
}
class_alias(CasingCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedStr as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$methods = ['testLower', 'testUpper', 'testLcfirst', 'testUcfirst'];
foreach ($methods as $method) $test->$method();
$original = count($events);
$texts = ['', 'aBc', 'Straße', 'ßeta', 'ﬃrst', 'İstanbul', 'Iıİi', 'ΜΆΙΟΣ', 'ΟΣ', 'Σ', 'AΣ', 'AΣA', 'AΣ A', "AΣ\u{301}", "AΣ\u{301}A", "AΣ'", "AΣ'A", "\u{10428}tail", 'ǆuro', "\u{345}Σ", "A\u{345}Σ", "AΣ\u{345}A", '中文', "😀ABC", "A\0Σ"];
foreach ($texts as $text) foreach (['lower', 'upper', 'lcfirst', 'ucfirst'] as $method) ObservedStr::$method($text);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
