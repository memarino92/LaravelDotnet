<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
class ContainmentCases
{
    public function assertEquals($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned containment assertion failed.'); }
}
class_alias(ContainmentCases::class, 'PHPUnit\\Framework\\TestCase');
require $argv[1].'/SupportStrTest.php';
$class = 'Illuminate\\Tests\\Support\\SupportStrTest';
$test = new $class;
$cases = [];
$methods = ['contains' => ['testStrContains', 'strContainsProvider'], 'containsAll' => ['testStrContainsAll', 'strContainsAllProvider'], 'doesntContain' => ['testStrDoesntContain', 'strDoesntContainProvider']];
foreach ($methods as $method => [$testMethod, $provider]) foreach ($class::$provider() as $arguments) {
    $test->$testMethod(...$arguments);
    [$haystack, $needles, $expected] = $arguments;
    $kind = $needles instanceof \Illuminate\Support\Collection ? 'collection' : 'value';
    $cases[] = ['source' => $testMethod, 'method' => $method, 'haystack' => $haystack, 'needles' => $kind === 'collection' ? $needles->all() : $needles, 'kind' => $kind, 'ignoreCase' => $arguments[3] ?? false, 'expected' => $expected];
}
$original = count($cases);
foreach ([null, '', 'Taylor Otwell', 'ΟΣ', 'İSTANBUL', 'Straße', '😀AbC'] as $haystack) foreach ([[], [''], ['Taylor'], ['taylor', 'otwell'], ['missing', 'AbC'], ['Σ'], ['i'], ['straße']] as $needles) foreach ([false, true] as $ignoreCase) foreach (array_keys($methods) as $method) foreach (['value', 'generator'] as $kind) {
    $source = $kind === 'generator' ? (function () use ($needles) { yield from $needles; })() : $needles;
    $cases[] = ['source' => 'containmentMatrix', 'method' => $method, 'haystack' => $haystack, 'needles' => $needles, 'kind' => $kind, 'ignoreCase' => $ignoreCase, 'expected' => \Illuminate\Support\Str::$method($haystack, $source, $ignoreCase)];
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => array_column($methods, 0), 'originalAssertions' => $original, 'cases' => $cases], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
