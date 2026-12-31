<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedWordInitials
{
    public static function __callStatic($method, $arguments)
    {
        $result = \Illuminate\Support\Str::$method(...$arguments);
        $GLOBALS['events'][] = ['method' => $method, 'text' => $arguments[0], 'capitalize' => $method === 'initials' ? ($arguments[1] ?? false) : false, 'separators' => $method === 'ucwords' ? ($arguments[1] ?? " \t\r\n\f\v") : '', 'expected' => $result];
        return $result;
    }
}
class WordInitialCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned word-initial assertion failed.'); }
}
class_alias(WordInitialCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedWordInitials as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$methods = ['testStringInitials', 'testUcwords'];
foreach ($methods as $method) $test->$method();
$original = count($events);
foreach (['', ' ', 'james bond', 'ßeta ﬃrst', 'ǆuro ǅURO', "james\u{a0}bond", "james\u{2028}bond", "james\u{85}bond", "james\u{1c}bond", "\u{10428}word emoji😀", '😀 next', 'foo-bar_baz', 'aaa', 'aabaca', '1lower', "a\0b", 'μαμα мыла', 'İstanbul izmir', '❤multi☆byte'] as $text) {
    foreach ([false, true] as $capitalize) ObservedWordInitials::initials($text, $capitalize);
    foreach ([" \t\r\n\f\v", '-', '_', 'a', 'ab', '😀', '❤☆', "\0", 'ǆ'] as $separators) ObservedWordInitials::ucwords($text, $separators);
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
