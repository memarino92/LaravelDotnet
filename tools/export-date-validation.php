<?php

namespace LaravelDotnetReference;

use DateTime;
use DateTimeImmutable;
use DateTimeInterface;
use Illuminate\Support\Carbon;
use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use RuntimeException;

require $argv[3] ?? __DIR__.'/reference-validation/vendor/autoload.php';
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

    public function __construct($translator, array $data, array $rules, array $messages = [], array $attributes = [])
    {
        $this->originalData = $data;
        $this->originalRules = $rules;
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
        $convert = function ($value) use (&$convert, &$nativeDates) {
            if ($value instanceof DateTimeInterface) {
                $nativeDates = true;
                return $value->format('Y-m-d\TH:i:s.uP');
            }
            return is_array($value) ? array_map($convert, $value) : $value;
        };
        $data = $convert($validator->originalData);
        $this->rows[] = [
            'source' => $this->method,
            'input' => $data,
            'rules' => $validator->originalRules,
            'nativeDates' => $nativeDates,
            'valid' => RecordingValidator::$operation === 'passes' ? $expected : ! $expected,
        ];
    }
}

$methods = [
    'testValidateDateAndFormat', 'testDateEquals',
    'testDateEqualsRespectsCarbonTestNowWhenParameterIsRelative',
    'testBeforeAndAfter', 'testBeforeAndAfterWithFormat',
    'testBeforeAndAfterDoNotThrowOnNonDateValues', 'testWeakBeforeAndAfter',
];
$source = file_get_contents($argv[1].'/ValidationValidatorTest.php');
$declarations = '';
foreach ($methods as $method) {
    if (! preg_match('/    public function '.preg_quote($method, '/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s', $source, $match)) {
        throw new RuntimeException("Missing pinned method $method.");
    }
    // Keep built-in date() calls deterministic under the same frozen clock as Carbon.
    $methodSource = preg_replace('/(?<![\w>])date\(/', 'Carbon::now()->format(', $match[0]);
    $methodSource = preg_replace('/new (DateTime(?:Immutable)?)(?=\s*[,;\]])/', "new \$1('2018-01-01 00:00:00', new \\DateTimeZone('UTC'))", $methodSource);
    $declarations .= $methodSource."\n";
}
eval('namespace LaravelDotnetReference; use DateTime; use DateTimeImmutable; use Illuminate\Support\Carbon; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayCases extends Cases {'.$declarations.'}');
$cases = new ReplayCases;
try {
    foreach ($methods as $method) {
        Carbon::setTestNow(new Carbon('2018-01-01 00:00:00', 'UTC'));
        $cases->method = $method;
        $cases->$method();
        \Illuminate\Validation\Validator::flushState();
    }
    Carbon::setTestNow(new Carbon('2018-01-01 00:00:00', 'UTC'));
    $cases->method = 'additionalDateRegressions';
    $translator = $cases->getIlluminateArrayTranslator();
    foreach ([
        ['2018', '2018-01-01 20:18:00'],
        ['1325376000', '6000-01-01 13:25:37'],
        ['2024-02-30', '2024-03-01'],
        ['01-02-2024', '2024-02-01'],
        ['1.2.2024', '2024-02-01'],
        ['2000-01-01 24:30:00', '2000-01-02 00:30:00'],
        ['2024-00-01', '2023-12-01'],
        ['2000-01-01 00:00:60', '2000-01-01 00:01:00'],
        ['February 30, 2024', '2024-03-01'],
        ['today', '2018-01-01'],
        ['tomorrow', '2018-01-02'],
        ['+1 day', '2018-01-02'],
        ['1 day ago', '2017-12-31'],
        ['next monday', '2018-01-08'],
        ['last sunday', '2017-12-31'],
        [0, '@0'], [2018, '@2018'], [1.5, '@1.5'],
        ['1970-01-01 00:00:00', 'absent'],
        ['1969-12-31 23:59:59', 'absent'],
        ['invalid', 'also_invalid'],
        ['2000-01-01 00:00:00.100000', '2000-01-01 00:00:00.100001'],
    ] as [$value, $reference]) {
        foreach (['date_equals', 'before', 'before_or_equal', 'after', 'after_or_equal'] as $rule) {
            new RecordingValidator($translator, ['x' => $value], ['x' => $rule.':'.$reference]);
            $cases->captureCurrent();
        }
        new RecordingValidator($translator, ['x' => $value], ['x' => 'date']);
        $cases->captureCurrent();
    }
    foreach ([
        ['2024-02-29', 'Y-m-d', '2024-02-30'],
        ['01/03/2024', 'd/m/Y', '31/02/2024'],
        ['2000-01-01 01:00+0100', 'Y-m-d H:iO', '2000-01-01 00:00+0000'],
        ['2000-01-01 00:00:00.100000', 'Y-m-d H:i:s.u', '2000-01-01 00:00:00.100001'],
    ] as [$value, $format, $reference]) {
        foreach (['date_equals', 'before', 'before_or_equal', 'after', 'after_or_equal'] as $rule) {
            new RecordingValidator($translator, ['x' => $value], ['x' => 'date_format:'.$format.'|'.$rule.':'.$reference]);
            $cases->captureCurrent();
        }
    }
} finally {
    Carbon::setTestNow();
}
$output = ['now' => '2018-01-01T00:00:00+00:00', 'cases' => $cases->rows];
if (file_put_contents($argv[2], json_encode($output, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n") === false) {
    throw new RuntimeException("Could not write $argv[2].");
}
