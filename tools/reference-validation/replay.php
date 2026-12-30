<?php

namespace LaravelDotnetReference;

use DateTimeInterface;
use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use RuntimeException;

require $argv[3] ?? __DIR__.'/vendor/autoload.php';
date_default_timezone_set('UTC');
$traitFile = (new \ReflectionClass(\Illuminate\Validation\Concerns\ValidatesAttributes::class))->getFileName();
if (hash_file('sha256', $traitFile) !== hash_file('sha256', $argv[1].'/ValidatesAttributes.php')) {
    throw new RuntimeException('Installed validation code differs from the pinned source.');
}

class RecordingValidator extends \Illuminate\Validation\Validator
{
    public static ?self $last = null;
    public static string $operation = '';
    public array $originalData;
    public array $originalRules;
    public array $originalMessages;
    public array $originalAttributes;

    public function __construct($translator, array $data, array $rules, array $messages = [], array $attributes = [])
    {
        $this->originalData = $data;
        $this->originalRules = $rules;
        $this->originalMessages = $messages;
        $this->originalAttributes = $attributes;
        parent::__construct($translator, $data, $rules, $messages, $attributes);
        self::$last = $this;
    }

    public function passes()
    {
        $result = parent::passes();
        self::$last = $this;
        self::$operation = 'passes';
        return $result;
    }

    public function fails()
    {
        $result = !parent::passes();
        self::$last = $this;
        self::$operation = 'fails';
        return $result;
    }
}

class Cases
{
    public array $rows = [];
    public string $method = '';

    public function getIlluminateArrayTranslator()
    {
        return new Translator(new ArrayLoader, 'en');
    }

    public function assertTrue($actual) { $this->record($actual, true); }
    public function assertFalse($actual) { $this->record($actual, false); }
    public function captureCurrent(): void
    {
        $actual = RecordingValidator::$last->passes();
        $this->record($actual, $actual);
    }

    private function record(bool $actual, bool $expected): void
    {
        if ($actual !== $expected) {
            throw new RuntimeException("Pinned assertion failed in {$this->method} at row ".count($this->rows));
        }
        $validator = RecordingValidator::$last ?? throw new RuntimeException('No recorded validator.');
        $nativeDates = false;
        $nativeStringable = false;
        $convert = function ($value) use (&$convert, &$nativeDates, &$nativeStringable) {
            if ($value instanceof DateTimeInterface) {
                $nativeDates = true;
                return $value->format('Y-m-d\TH:i:s.uP');
            }
            if (is_object($value) && method_exists($value, '__toString')) {
                $nativeStringable = true;
                return (string) $value;
            }
            return is_array($value) ? array_map($convert, $value) : $value;
        };
        $data = $convert($validator->originalData);
        $row = [
            'source' => $this->method,
            'input' => $data,
            'rules' => $validator->originalRules,
            'nativeDates' => $nativeDates,
            'valid' => RecordingValidator::$operation === 'passes' ? $expected : ! $expected,
        ];
        if ($nativeStringable) $row['nativeStringable'] = true;
        $this->rows[] = $row;
    }
}
