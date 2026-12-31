<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedDeduplication
{
    public static function deduplicate($text, $characters = ' ')
    {
        $result = \Illuminate\Support\Str::deduplicate($text, $characters);
        $GLOBALS['events'][] = ['text' => $text, 'characters' => $characters, 'expected' => $result];
        return $result;
    }
}
class DeduplicationCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned deduplication assertion failed.'); }
}
class_alias(DeduplicationCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedDeduplication as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testDedup();
$original = count($events);
foreach (['', 'aaaa', 'abbbababb', 'a😀😀😀b', 'だだムだ', '$111 $000', '\\111\\1', '***..', "a\0\0b", ' foo   bar  '] as $text) foreach ([' ', 'a', 'ab', '😀', 'だ', '$1', '$0', '\\1', '*', '.', "\0", [], [' ', 'a'], ['a', 'ab'], ['ab', 'a']] as $characters) ObservedDeduplication::deduplicate($text, $characters);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => ['testDedup'], 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
