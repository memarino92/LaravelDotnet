<?php

namespace LaravelDotnetReference;

use Illuminate\Container\Container;
use Illuminate\Support\Arr;
use Illuminate\Support\Facades\Facade;
use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use Illuminate\Validation\ValidationServiceProvider;
use Illuminate\Validation\Validator;
use Illuminate\Validation\Rules\Email;

require $argv[3] ?? __DIR__.'/reference-validation/vendor/autoload.php';
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Validation\Concerns\ValidatesAttributes::class))->getFileName()) !== hash_file('sha256', $argv[1].'/ValidatesAttributes.php')) throw new \RuntimeException('Installed validation differs from pinned source.');
if (hash_file('sha256', (new \ReflectionClass(Email::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Email.php')) throw new \RuntimeException('Installed email builder differs from pinned source.');
$container = Container::getInstance();
$container->bind('translator', function () {
    $translator = new Translator(new ArrayLoader, 'en');
    $translator->addLines(['validation.email' => 'The :attribute must be a valid email address.'], 'en');
    return $translator;
});
Facade::setFacadeApplication($container);
(new ValidationServiceProvider($container))->register();
class FluentEmailCases
{
    protected const ATTRIBUTE = 'my_email';
    protected const ATTRIBUTE_REPLACED = 'my email';
    public string $method = '';
    public array $rows = [];
    public int $knownDivergences = 0;
    public function assertInstanceOf($class, $value) { if (!$value instanceof $class) throw new \RuntimeException('Unexpected default rule type.'); }
    protected function passes($rule, $values) { $this->record($rule, $values, true, []); }
    protected function fails($rule, $values, $expectedMessages, $customValidationMessage = null) { $this->record($rule, $values, false, $expectedMessages, $customValidationMessage); }
    private function record($rule, $values, bool $expected, array $expectedMessages, ?string $customValidationMessage = null): void
    {
        foreach (Arr::wrap($values) as $value) {
            $validator = new Validator(Container::getInstance()->make('translator'), [self::ATTRIBUTE => $value], [self::ATTRIBUTE => is_object($rule) ? clone $rule : $rule], $customValidationMessage ? [self::ATTRIBUTE.'.email' => $customValidationMessage] : []);
            $actual = $validator->passes();
            $declarations = $rule instanceof Email ? (new \ReflectionMethod(Email::class, 'buildValidationRules'))->invoke($rule) : [$rule];
            $knownDivergence = $this->method === 'testEmailsThatFailWithNativeValidationAndRfcCompliant' && $value === ' space@domain.com' && $declarations === ['email:rfc'];
            if ($knownDivergence) {
                if ($expected !== false || $actual !== true || $validator->messages()->get(self::ATTRIBUTE) !== []) throw new \RuntimeException('Known source/runtime divergence changed.');
                $this->knownDivergences++;
            } elseif ($actual !== $expected || $validator->messages()->get(self::ATTRIBUTE) !== $expectedMessages) {
                throw new \RuntimeException('Pinned email assertion failed in '.$this->method.' for '.json_encode($value));
            }
            $this->rows[] = ['source' => $this->method, 'input' => [self::ATTRIBUTE => $value], 'rules' => [self::ATTRIBUTE => implode('|', $declarations)],
                'policy' => $rule instanceof Email ? get_object_vars($rule) : null, 'valid' => $actual, 'upstreamExpected' => $expected];
            if (count($declarations) > 1) $this->rows[array_key_last($this->rows)]['additionalRules'] = array_slice($declarations, 1);
            if ($customValidationMessage !== null) {
                $this->rows[array_key_last($this->rows)]['customMessage'] = $customValidationMessage;
                $this->rows[array_key_last($this->rows)]['messages'] = $expectedMessages;
            }
        }
    }
}
$source = file_get_contents($argv[1].'/ValidationEmailRuleTest.php');
preg_match_all('/    public function (test\w+)\(([^)]*)\)/', $source, $matches, PREG_SET_ORDER);
$excluded = ['testValidateMxRecord', 'testCombiningRules'];
$methods = []; $declarations = '';
foreach ($matches as $signature) {
    $method = $signature[1];
    if (in_array($method, $excluded, true)) continue;
    if (!preg_match('/    public function '.$method.'\(.*?\n    \}\n/s', $source, $match)) throw new \RuntimeException('Missing method '.$method);
    $declarations .= $match[0];
    if ($signature[2] === '') $methods[$method] = [[]];
    else {
        if (!preg_match('/((?:    #\[TestWith[^\n]+\n)+)    public function '.$method.'\(/', $source, $attributes)) throw new \RuntimeException('Missing inputs for '.$method);
        preg_match_all('/#\[TestWith\((.*)\)\]/', $attributes[1], $inputs);
        foreach ($inputs[1] as $input) $methods[$method][] = eval('return '.$input.';');
    }
}
eval('namespace LaravelDotnetReference; use Illuminate\Validation\Rules\Email; use Illuminate\Validation\Rule; class ReplayFluentEmailCases extends FluentEmailCases {'.$declarations.'}');
$cases = new ReplayFluentEmailCases;
foreach ($methods as $method => $inputs) {
    $cases->method = $method;
    foreach ($inputs as $input) $cases->$method(...$input);
    Email::$defaultCallback = null;
}
if ($cases->knownDivergences !== 1) throw new \RuntimeException('Expected one documented source/runtime divergence.');
file_put_contents($argv[2], json_encode(['cases' => $cases->rows], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
