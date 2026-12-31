<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
$installed = (new \ReflectionClass(\Illuminate\Support\Traits\Tappable::class))->getFileName();
if (hash_file('sha256', $installed) !== hash_file('sha256', $argv[1].'/Tappable.php')) {
    throw new \RuntimeException('Installed Tappable differs from pinned source.');
}
$proxy = (new \ReflectionClass(\Illuminate\Support\HigherOrderTapProxy::class))->getFileName();
if (hash_file('sha256', $proxy) !== hash_file('sha256', $argv[1].'/HigherOrderTapProxy.php')) {
    throw new \RuntimeException('Installed tap proxy differs from pinned source.');
}
class TappableCases
{
    public ?string $expectedException = null;
    public array $assertions = [];
    public function assertSame($expected, $actual)
    {
        if ($expected !== $actual) throw new \RuntimeException('Pinned Tappable equality failed.');
        $this->assertions[] = $expected;
    }
    public function expectException($class) { $this->expectedException = $class; }
}
class_alias(TappableCases::class, 'PHPUnit\\Framework\\TestCase');
require $argv[1].'/SupportTappableTest.php';
$class = 'Illuminate\\Tests\\Support\\SupportTappableTest';
$cases = [];
foreach ((new \ReflectionClass($class))->getMethods(\ReflectionMethod::IS_PUBLIC) as $method) {
    if (!str_starts_with($method->getName(), 'test')) continue;
    $test = new $class;
    $error = null;
    try {
        $method->invoke($test);
        if ($test->expectedException !== null) throw new \RuntimeException('Missing expected exception.');
    } catch (\Throwable $caught) {
        if ($test->expectedException === null || !is_a($caught, $test->expectedException)) throw $caught;
        $error = $test->expectedException;
    }
    $cases[] = ['source' => $method->getName(), 'assertions' => $test->assertions, 'error' => $error];
}
$target = new \stdClass;
$calls = 0;
$returned = tap($target, static function ($value) use (&$calls) { $calls++; return 'discarded'; });
if ($returned !== $target || $calls !== 1) throw new \RuntimeException('Tap identity failed.');
restore_error_handler();
file_put_contents($argv[2], json_encode(['cases' => $cases, 'callbackIdentity' => true, 'callbackCalls' => $calls], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
