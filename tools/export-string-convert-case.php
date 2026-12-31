<?php

namespace LaravelDotnetReference;

require $argv[3];
if (PHP_VERSION !== '8.4.29' || mb_substitute_character() !== 63) throw new \RuntimeException('Use pinned PHP 8.4.29 with its default substitution character.');
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
$codePages = ['UTF-8' => 65001, 'ISO-8859-1' => 28591, 'ISO-8859-9' => 28599, 'Windows-1252' => 1252, 'UTF-16LE' => 1200, 'UTF-16BE' => 1201, 'UTF-32LE' => 12000, 'UTF-32BE' => 12001, 'ASCII' => 20127];
class ObservedConvertCase
{
    public static function convertCase($text, $mode = MB_CASE_FOLD, $encoding = 'UTF-8')
    {
        $row = ['input' => base64_encode($text), 'mode' => $mode, 'encoding' => $encoding, 'codePage' => $GLOBALS['codePages'][$encoding], 'unicode' => $encoding === 'UTF-8' && preg_match('//u', $text) ? $text : null];
        try { $result = \Illuminate\Support\Str::convertCase($text, $mode, $encoding); $row['expected'] = base64_encode($result); $GLOBALS['events'][] = $row; return $result; }
        catch (\ValueError $error) { $row['error'] = 'ValueError'; $GLOBALS['events'][] = $row; throw $error; }
    }
}
class ConvertCaseCases
{
    public ?string $expectedException = null;
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned ConvertCase assertion failed.'); }
    public function expectException($class) { $this->expectedException = $class; }
}
class_alias(ConvertCaseCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedConvertCase as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
try { $test->testConvertCase(); throw new \RuntimeException('Missing expected mode error.'); }
catch (\Throwable $error) { if ($test->expectedException === null || !is_a($error, $test->expectedException)) throw $error; }
$original = count($events);
$modes = ['Upper' => MB_CASE_UPPER, 'Lower' => MB_CASE_LOWER, 'Title' => MB_CASE_TITLE, 'Fold' => MB_CASE_FOLD, 'UpperSimple' => MB_CASE_UPPER_SIMPLE, 'LowerSimple' => MB_CASE_LOWER_SIMPLE, 'TitleSimple' => MB_CASE_TITLE_SIMPLE, 'FoldSimple' => MB_CASE_FOLD_SIMPLE];
$texts = ['', 'Straße ﬃRST', 'İIıi ΣΟΣ', 'ǆuro ǅURO', "\u{345}abc a\u{345}Σ", "AΣ\u{301}A", 'μµiI', 'A😀B', 'HELLO world', "\0Hi\nThere"];
foreach ($codePages as $encoding => $codePage) foreach ($texts as $text) foreach ($modes as $mode) ObservedConvertCase::convertCase(mb_convert_encoding($text, $encoding, 'UTF-8'), $mode, $encoding);
foreach (['ISO-8859-1', 'ISO-8859-9'] as $encoding) for ($code = 0; $code < 256; $code++) foreach ([chr($code), 'a'.chr($code).'I'] as $text) foreach ($modes as $mode) ObservedConvertCase::convertCase($text, $mode, $encoding);
foreach (["\xffa", "\xc0\xaf", "\xe2(\xa1", "\xed\xa0\x80", "\xf0\x80\x80\x80", "\xe2\x82"] as $text) foreach ($modes as $mode) ObservedConvertCase::convertCase($text, $mode);
foreach ([-1, 8, 99] as $mode) { try { ObservedConvertCase::convertCase('', $mode); } catch (\ValueError) { } }
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => ['testConvertCase'], 'originalAssertions' => $original, 'modes' => $modes, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
