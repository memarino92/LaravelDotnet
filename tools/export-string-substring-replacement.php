<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedSubstringReplacement
{
    public static function substrReplace($subject, $replacement, $offset = 0, $length = null)
    {
        $row = ['subject' => $subject, 'replacement' => $replacement, 'offset' => $offset, 'length' => $length];
        try {
            $result = \Illuminate\Support\Str::substrReplace($subject, $replacement, $offset, $length);
            $row['expected'] = $result;
            $GLOBALS['events'][] = $row;
            return $result;
        } catch (\TypeError $error) { $row['error'] = 'TypeError'; $GLOBALS['events'][] = $row; throw $error; }
    }
}
class SubstringReplacementCases
{
    public ?string $expectedException = null;
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned substring replacement assertion failed.'); }
    public function expectException($class) { $this->expectedException = $class; }
}
class_alias(SubstringReplacementCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedSubstringReplacement as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$methods = ['testSubstrReplace', 'testSubstrReplaceWithMultibyte', 'testSubstrReplaceWithArrays', 'testSubstrReplaceWithArrayOffsetRequiresArraySubject', 'testSubstrReplaceWithArrayLengthRequiresArraySubject'];
foreach ($methods as $method) {
    $test = new \Illuminate\Tests\Support\SupportStrTest;
    try { $test->$method(); if ($test->expectedException !== null) throw new \RuntimeException('Missing expected substring replacement error.'); }
    catch (\Throwable $error) { if ($test->expectedException === null || !is_a($error, $test->expectedException)) throw $error; }
}
$original = count($events);
foreach (['', 'abc', 'A😀Бä', ['abc', 'A😀Бä'], ['first' => 'abc', 'second' => 'A😀Бä']] as $subject) foreach (['X', [], ['X'], ['second' => 'Y', 'first' => 'Z']] as $replacement) foreach ([-9, -1, 0, 1, 9, [], [1], ['second' => -1, 'first' => 2]] as $offset) foreach ([null, -2, 0, 2, 99, [], [0], ['second' => 1, 'first' => -1]] as $length) {
    try { ObservedSubstringReplacement::substrReplace($subject, $replacement, $offset, $length); }
    catch (\TypeError $error) { if (is_array($subject) || (!is_array($offset) && !is_array($length))) throw $error; }
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
