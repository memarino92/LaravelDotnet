<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedNaming
{
    public static function __callStatic($method, $arguments)
    {
        $result = \Illuminate\Support\Str::$method(...$arguments);
        $GLOBALS['events'][] = ['method' => $method, 'text' => $arguments[0], 'normalize' => in_array($method, ['studly', 'pascal'], true) ? ($arguments['normalize'] ?? $arguments[1] ?? false) : false, 'delimiter' => $method === 'snake' ? ($arguments[1] ?? '_') : '_', 'expected' => $result];
        return $result;
    }
}
class NamingCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned naming assertion failed.'); }
}
class_alias(NamingCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedNaming as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$methods = ['testStudly', 'testPascal', 'testCamel', 'testSnake', 'testKebab'];
foreach ($methods as $method) $test->$method();
$original = count($events);
foreach (['', 'fooBar', 'XML_HTTP_REQUEST', 'ßeta_value', 'ﬃrst_word', 'İSTANBUL_TEST', 'AΣA Test', 'ŻółtaŁódka', '😀NextWord', "foo\tbar\nBAZ", "foo\u{a0}bar", "foo\u{2028}bar", "foo\u{85}bar", "foo\u{1c}bar", 'two--words', 'Foo1Bar', 'ALL_CAPS', 'ALLCAPS mixedWord', 'aBC'] as $text) {
    foreach (['studly', 'pascal'] as $method) foreach ([false, true] as $normalize) ObservedNaming::$method($text, $normalize);
    ObservedNaming::camel($text);
    ObservedNaming::kebab($text);
    foreach (['_', '__', '-', ' ', '', '$1', '$2', '${1}', '\\1', '\\', '2', '12', '😀', '\\$', '$0'] as $delimiter) ObservedNaming::snake($text, $delimiter);
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
