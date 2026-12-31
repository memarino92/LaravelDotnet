<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedExcerpts
{
    public static function excerpt($text, $phrase = '', $options = [])
    {
        $result = \Illuminate\Support\Str::excerpt($text, $phrase, $options);
        $GLOBALS['events'][] = ['text' => $text, 'phrase' => $phrase, 'radius' => $options['radius'] ?? 100, 'omission' => $options['omission'] ?? '...', 'expected' => $result];
        return $result;
    }
}
class ExcerptCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned excerpt assertion failed.'); }
    public function assertNull($actual) { $this->assertSame(null, $actual); }
}
class_alias(ExcerptCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedExcerpts as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testStrExcerpt();
$original = count($events);
foreach ([null, '', 'abc', ' a b c ', 'Σ sigma ſ', 'A😀B world', "foo\nbar", "foo\n", "foo\rbar", "a\r\nb", "foo\u{a0}bar", "\u{200b}foo\u{200b}bar", '<b>foo</b> bar', 'ß ss ẞ', 'åèö - 二 sān 大åèö'] as $text) foreach ([null, '', 'a', 'B', 'S', 'ſ', 'Σ', "\n", "\r\n", '/', '[', '😀', 'foo'] as $phrase) foreach ([-3, -1, 0, 1, 4, 100] as $radius) foreach (['...', '?'] as $omission) ObservedExcerpts::excerpt($text, $phrase, ['radius' => $radius, 'omission' => $omission]);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => ['testStrExcerpt'], 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
