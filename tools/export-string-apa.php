<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedApa
{
    public static function apa($text)
    {
        $result = \Illuminate\Support\Str::apa($text);
        $GLOBALS['events'][] = ['text' => $text, 'expected' => $result];
        return $result;
    }
}
class ApaCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned APA assertion failed.'); }
}
class_alias(ApaCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedApa as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testStringApa();
$original = count($events);
foreach (['and', 'the', 'à', 'une', 'par', 'beyond'] as $minor) foreach ([' ', '. ', '! ', '? ', ': ', '— ', ', ', '; ', '-'] as $boundary) {
    ObservedApa::apa('first'.$boundary.$minor.' last');
    ObservedApa::apa($minor.'-end');
}
foreach (['', '   ', "\t\0\r", "\f", "\u{a0}", "\u{2028}", 'ßeta ﬃrst', '-a--the-', 'a-b', 'a - b', 'FIRST and LAST', "  first\tand\nlast  ", "first\u{a0}and\u{a0}last", "\0the", 'ǆuro and ǅURO', 'ΟΣ and Σ', 'first... the end', 'first:— the end'] as $text) ObservedApa::apa($text);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => ['testStringApa'], 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
