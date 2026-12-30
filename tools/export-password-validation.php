<?php

namespace LaravelDotnetReference;

use Illuminate\Container\Container;
use Illuminate\Support\Arr;
use Illuminate\Support\Facades\Facade;
use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use Illuminate\Validation\Rules\Password;
use Illuminate\Validation\ValidationServiceProvider;
use Illuminate\Contracts\Validation\UncompromisedVerifier;

require __DIR__.'/reference-validation/replay.php';
if (hash_file('sha256', (new \ReflectionClass(Password::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Password.php')) throw new \RuntimeException('Installed password builder differs from pinned source.');
function resolve($abstract) { return Container::getInstance()->make($abstract); }
$container = Container::getInstance();
$container->bind('translator', fn () => new Translator(new ArrayLoader, 'en'));
Facade::setFacadeApplication($container);
(new ValidationServiceProvider($container))->register();
$container->make('validator')->resolver(fn ($translator, $data, $rules, $messages, $attributes) => new RecordingValidator($translator, $data, $rules, $messages, $attributes));
class PasswordCases
{
    public string $method = '';
    public array $rows = [];
    private array $breachCounts = [];
    protected function fakePwnedPasswordsApi(array $counts): void
    {
        $this->breachCounts = $counts;
        Container::getInstance()->instance(UncompromisedVerifier::class, new class($counts) implements UncompromisedVerifier {
            public function __construct(private array $counts) {}
            public function verify($data) { return ($this->counts[$data['value']] ?? 0) <= $data['threshold']; }
        });
    }
    public function reset(): void { Password::$defaultCallback = null; $this->fakePwnedPasswordsApi([]); }
    public function assertSame($expected, $actual): void { if ($expected !== $actual) throw new \RuntimeException('Pinned assertion failed in '.$this->method.': '.json_encode([$expected, $actual])); }
    public function assertInstanceOf($type, $value): void { if (!$value instanceof $type) throw new \RuntimeException('Unexpected policy type.'); }
    public function assertArrayHasKey($key, $value): void { if (!array_key_exists($key, $value)) throw new \RuntimeException('Missing expected error key.'); }
    public function assertStringContainsString($needle, $value): void { if (!str_contains($value, $needle)) throw new \RuntimeException('Missing expected message.'); }
    public function assertTrue($actual): void { $this->capture($actual, true); }
    public function assertFalse($actual): void { $this->capture($actual, false); }
    protected function passes($rule, $values): void { $this->assertValidationRules($rule, $values, true, []); }
    protected function fails($rule, $values, $messages): void { $this->assertValidationRules($rule, $values, false, $messages); }
    protected function assertValidationRules($rule, $values, $expected, $messages): void
    {
        foreach ($values as $value) {
            $validator = new RecordingValidator(Container::getInstance()->make('translator'), ['my_password' => $value, 'my_password_confirmation' => $value], ['my_password' => is_object($rule) ? clone $rule : $rule]);
            $this->capture($validator->passes(), $expected);
            $this->assertSame($expected ? [] : ['my_password' => $messages], $validator->messages()->toArray());
        }
    }
    public function captureAdditional($value, Password $policy, array $prefix): void
    {
        $validator = new RecordingValidator(Container::getInstance()->make('translator'), ['my_password' => $value, 'my_password_confirmation' => $value], ['my_password' => [...$prefix, $policy]]);
        $actual = $validator->passes();
        $this->capture($actual, $actual);
    }
    private function capture(bool $actual, bool $expected): void
    {
        $this->assertSame($expected, $actual);
        $validator = RecordingValidator::$last;
        $attribute = array_key_first($validator->originalRules);
        $outer = Arr::wrap($validator->originalRules[$attribute]);
        $password = null; $declarations = [];
        foreach ($outer as $rule) {
            if ($rule instanceof Password) { $password = $rule; $declarations[] = 'policy'; }
            else $declarations[] = $rule;
        }
        if (!$password) throw new \RuntimeException('No recorded password policy.');
        $policy = $password->appliedRules();
        $policy['customRules'] = array_map(function ($rule) {
            if (is_string($rule)) return $rule;
            return ['callback' => $rule instanceof \Closure ? 'closure' : 'object'];
        }, $policy['customRules']);
        foreach (['required', 'sometimes'] as $name) $policy[$name] = (new \ReflectionProperty(Password::class, $name))->getValue($password);
        $value = $validator->originalData[$attribute] ?? null;
        $this->rows[] = ['source' => $this->method, 'input' => $validator->originalData, 'attribute' => $attribute,
            'declaration' => implode('|', $declarations), 'policy' => $policy, 'breachCount' => is_string($value) ? ($this->breachCounts[$value] ?? 0) : 0,
            'valid' => $actual, 'messages' => $validator->messages()->toArray(), 'customMessages' => $validator->customMessages];
    }
}
$methods = ['testString', 'testMin', 'testMax', 'testConditional', 'testMixedCase', 'testLetters', 'testNumbers', 'testDefaultRules', 'testSymbols',
    'testUncompromised', 'testMessagesOrder', 'testRequired', 'testSometimes', 'testNullableWithEmptyString', 'testPassesWithCustomRules',
    'testCustomMessages', 'testItPassesWithValidDataIfTheSameValidationRulesAreReused', 'testRequiredWithMissingValue'];
$source = file_get_contents($argv[1].'/ValidationPasswordRuleTest.php');
$declarations = '';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\).*?\n    \}\n/s', $source, $match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations .= $match[0];
}
eval('namespace LaravelDotnetReference; use Illuminate\Validation\Rules\Password; use Illuminate\Contracts\Validation\Rule as RuleContract; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayPasswordCases extends PasswordCases {'.$declarations.'}');
$cases = new ReplayPasswordCases;
foreach ($methods as $method) { $cases->reset(); $cases->method = $method; $cases->$method(); }
$cases->method = 'passwordEmptyBailMatrix';
foreach (['', ' ', null, [], 123, 'ab', 'aaaa', 'a1'] as $value) {
    foreach ([[], ['nullable'], ['required']] as $prefix) {
        foreach (range(0, 3) as $variant) {
            $cases->reset();
            $policy = Password::min(3)->letters()->numbers();
            if ($variant === 1) $policy->rules(['bail', 'max:4']);
            if ($variant === 2) $policy->rules(['min:5', 'max:6']);
            if ($variant === 3) { Password::defaults($policy); $policy = Password::required(); }
            $cases->captureAdditional($value, $policy, $prefix);
        }
    }
}
$cases->reset();
file_put_contents($argv[2], json_encode(['cases' => $cases->rows], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
