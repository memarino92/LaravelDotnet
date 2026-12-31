<?php

namespace LaravelDotnetReference;

require $argv[3];
if (PHP_VERSION !== '8.4.29' || setlocale(LC_CTYPE, 'C') !== 'C') throw new \RuntimeException('Use the pinned PHP 8.4.29 runtime with C character classification.');
class InvalidCharacterRange extends \RuntimeException {}
set_error_handler(static function ($severity, $message) {
    if ($severity === E_WARNING && str_contains($message, 'Invalid') && str_contains($message, "'..'-range")) throw new InvalidCharacterRange($message);
    throw new \RuntimeException($message);
});
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedWordCount
{
    public static function wordCount($text, $characters = null)
    {
        $row = ['text' => base64_encode($text), 'characters' => $characters === null ? null : base64_encode($characters)];
        try { $result = \Illuminate\Support\Str::wordCount($text, $characters); $row['expected'] = $result; $GLOBALS['events'][] = $row; return $result; }
        catch (InvalidCharacterRange $error) { $row['error'] = 'InvalidCharacterRange'; $GLOBALS['events'][] = $row; throw $error; }
    }
}
class WordCountCases
{
    public function assertEquals($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned word-count assertion failed.'); }
}
class_alias(WordCountCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedWordCount as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testWordCount();
$original = count($events);
foreach (['', 'Hello, world!', "''", '--', '---', "don't", 'a--b', "a\0b", 'мама мыла раму', 'éA éB', 'a1b2c', ' . a..b . '] as $text) foreach ([null, '', '0..9', "'", '-', "\0", 'абвгдеёжзийклмнопрстуфхцчшщъыьэюя', "\0..\xff", '....', '..', 'a..', 'z..a', 'a..b..c'] as $characters) {
    try { ObservedWordCount::wordCount($text, $characters); } catch (InvalidCharacterRange) { }
}
for ($code = 0; $code < 256; $code++) foreach ([null, chr($code), "\0..\xff"] as $characters) foreach ([chr($code), 'a'.chr($code).'b'] as $text) {
    try { ObservedWordCount::wordCount($text, $characters); } catch (InvalidCharacterRange) { }
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['php' => PHP_VERSION, 'ctype' => setlocale(LC_CTYPE, 0), 'originalMethods' => ['testWordCount'], 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
