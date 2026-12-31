<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = [];
class ObservedBase64
{
    public static function __callStatic($method, $arguments)
    {
        $result = \Illuminate\Support\Str::$method(...$arguments);
        $GLOBALS['events'][] = ['method' => $method, 'input' => base64_encode($arguments[0]), 'strict' => $arguments[1] ?? false, 'expected' => $method === 'toBase64' ? $result : ($result === false ? null : base64_encode($result))];
        return $result;
    }
}
class Base64Cases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned Base64 assertion failed.'); }
}
class_alias(Base64Cases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedBase64 as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$methods = ['testToBase64', 'testFromBase64'];
foreach ($methods as $method) $test->$method();
$original = count($events);
for ($code = 0; $code < 256; $code++) foreach ([chr($code).'Zg==', 'Z'.chr($code).'g==', 'Zg=='.chr($code)] as $text) foreach ([false, true] as $strict) ObservedBase64::fromBase64($text, $strict);
foreach (['', 'A', 'AA', 'AAA', 'AAAA', 'A=', 'AA=', 'AA==', 'AA===', '=', '==', '===', '====', 'A A', 'Zg=', 'Zg', 'Zg==', 'Zg==A', "Zg==\r\n", "Zg\v==", "Zg\f==", "Zg😀==", 'AB', 'AAB', 'SGVsbG8td29ybGQ_', "\xffZg=="] as $text) foreach ([false, true] as $strict) ObservedBase64::fromBase64($text, $strict);
foreach (['', 'foo', "\0\xff\xc3", '😀 Laravel', implode('', array_map(chr(...), range(0, 255)))] as $text) ObservedBase64::toBase64($text);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
