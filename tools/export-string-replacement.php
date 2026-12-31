<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
function replacementNative($value) {
    if ($value instanceof \Traversable) $value = iterator_to_array($value);
    return is_array($value) ? array_map(replacementNative(...), $value) : $value;
}
class ObservedReplacement
{
    public static function __callStatic($method, $arguments)
    {
        $search = replacementNative($arguments[0]);
        $replacement = $method === 'replace' ? replacementNative($arguments[1]) : '';
        $subject = replacementNative($arguments[$method === 'replace' ? 2 : 1]);
        $caseSensitive = $arguments[$method === 'replace' ? 3 : 2] ?? true;
        $binary = is_string($search) && is_string($replacement) && is_string($subject) && (!preg_match('//u', $search) || !preg_match('//u', $replacement) || !preg_match('//u', $subject));
        $row = ['method' => $method, 'caseSensitive' => $caseSensitive, 'binary' => $binary];
        if ($binary) { $row['search'] = base64_encode($search); $row['replacement'] = base64_encode($replacement); $row['subject'] = base64_encode($subject); }
        else { $row['search'] = $search; $row['replacement'] = $replacement; $row['subject'] = $subject; }
        try {
            $result = \Illuminate\Support\Str::$method(...$arguments);
            $row['expected'] = $binary ? base64_encode($result) : replacementNative($result);
            $GLOBALS['events'][] = $row;
            return $result;
        } catch (\TypeError $error) { $row['error'] = 'TypeError'; $GLOBALS['events'][] = $row; throw $error; }
    }
}
class ReplacementCases
{
    public ?string $expectedException = null;
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned replacement assertion failed.'); }
    public function expectException($class) { $this->expectedException = $class; }
}
class_alias(ReplacementCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedReplacement as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$methods = ['testReplace', 'testReplaceThrowsForScalarSearchAndArrayReplacement', 'testRemove'];
foreach ($methods as $method) {
    $test = new \Illuminate\Tests\Support\SupportStrTest;
    try { $test->$method(); if ($test->expectedException !== null) throw new \RuntimeException('Missing expected replacement error.'); }
    catch (\Throwable $error) { if ($test->expectedException === null || !is_a($error, $test->expectedException)) throw $error; }
}
$original = count($events);
foreach (['AaſžŽßẞss', ['first' => 'AaſžŽ', 'second' => 'ßẞss'], ['Aa', 'žŽ']] as $subject) foreach (['s', 'ſ', 'ß', ['s', 'ž'], ['ž', 's'], ['aa', 'b'], ['']] as $search) foreach (['X', ['Y', 'Z'], []] as $replacement) foreach ([false, true] as $caseSensitive) {
    try { ObservedReplacement::replace($search, $replacement, $subject, $caseSensitive); }
    catch (\TypeError $error) { if (is_array($search) || !is_array($replacement)) throw $error; }
    ObservedReplacement::remove($search, $subject, $caseSensitive);
}
foreach ([['ž', 'X', "caf\xC3 Ž ž"], ["\xC3", 'X', "bad\xC3AND"], ['ž', "\xC3", 'Ž ž'], ['S', 'X', "ſ s \xFF"]] as [$search, $replacement, $subject]) foreach ([false, true] as $caseSensitive) ObservedReplacement::replace($search, $replacement, $subject, $caseSensitive);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
