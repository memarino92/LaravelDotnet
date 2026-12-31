<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedCounted
{
    public static function counted($word, $count)
    {
        $result = \Illuminate\Support\Str::counted($word, $count);
        $GLOBALS['events'][] = ['word' => $word, 'count' => $count instanceof \Traversable ? iterator_to_array($count) : $count, 'expected' => $result];
        return $result;
    }
}
class CountedCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned counted assertion failed.'); }
}
class_alias(CountedCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedCounted as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testCounted();
$original = count($events);
foreach (['order', 'child', 'fish', 'person', 'goose', ''] as $word) foreach ([-2, -1, 0, 1, 2, 1000, [], ['a'], ['a', 'b'], collect(['a', 'b', 'c'])] as $count) ObservedCounted::counted($word, $count);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => ['testCounted'], 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
