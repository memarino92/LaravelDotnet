<?php

namespace LaravelDotnetReference;

require $argv[3];
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
foreach ([\Illuminate\Support\Traits\Conditionable::class => 'Conditionable.php', \Illuminate\Support\HigherOrderWhenProxy::class => 'HigherOrderWhenProxy.php'] as $class => $file) {
    if (hash_file('sha256', (new \ReflectionClass($class))->getFileName()) !== hash_file('sha256', $argv[1].'/'.$file)) throw new \RuntimeException('Conditionable source differs from pin.');
}
class ConditionableCases
{
    public array $assertions = [];
    public function assertSame($expected, $actual)
    {
        if ($expected !== $actual) throw new \RuntimeException('Pinned Conditionable equality failed.');
        $this->assertions[] = $expected;
    }
}
class_alias(ConditionableCases::class, 'PHPUnit\\Framework\\TestCase');
require $argv[1].'/SupportConditionableTest.php';
$class = 'Illuminate\\Tests\\Support\\SupportConditionableTest';
$cases = [];
foreach ((new \ReflectionClass($class))->getMethods(\ReflectionMethod::IS_PUBLIC) as $method) {
    if (!str_starts_with($method->getName(), 'test')) continue;
    $test = new $class;
    $method->invoke($test);
    $cases[] = ['source' => $method->getName(), 'assertions' => $test->assertions];
}
$matrix = [];
foreach (['when', 'unless'] as $method) foreach ([null, false, true, 0, 1, '', '0', 'value', [], [1]] as $condition) foreach ([null, false, 0, '', 'replacement'] as $returned) foreach ([false, true] as $resolver) foreach ([false, true] as $fallback) {
    $target = new \Illuminate\Tests\Support\ConditionableLogger;
    $calls = 0;
    $value = $resolver ? function ($target) use (&$calls, $condition) { $calls++; return $condition; } : $condition;
    $callback = function ($target, $value) use ($returned) { $target->log('selected', $value); return $returned; };
    $otherwise = $fallback ? function ($target, $value) use ($returned) { $target->log('default', $value); return $returned; } : null;
    $result = $target->$method($value, $callback, $otherwise);
    $matrix[] = ['method' => $method, 'condition' => $condition, 'returned' => $returned, 'resolver' => $resolver, 'fallback' => $fallback, 'calls' => $calls, 'log' => $target->values, 'sameTarget' => $result === $target, 'result' => $result === $target ? null : $result];
}
restore_error_handler();
file_put_contents($argv[2], json_encode(['cases' => $cases, 'matrix' => $matrix], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
