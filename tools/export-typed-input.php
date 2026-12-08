<?php

use Illuminate\Support\Traits\InteractsWithData;

require $argv[1].'/InteractsWithData.php';

function value($value) { return $value instanceof Closure ? $value() : $value; }

if (!function_exists('array_all')) {
    function array_all(array $items, callable $test): bool {
        foreach ($items as $key => $item) {
            if (!$test($item, $key)) return false;
        }
        return true;
    }
}

// Scalar examples from TestsInteractsWithDataContract, plus JSON and filter boundary cases.
$cases = [null, false, true, 0, 1, 456, -1, 1.0, 45.6, [], ['1'], ['x' => 1],
    'false', ' TRUE ', '1', '0', 'on', 'off', 'yes', 'no', '2', 'maybe', '', '   ',
    '123', '123.45', '078', ' 901 ', 'nan', '1ab', '2_000', '-5', '+5', '1.0', '1e3',
    '.6', '0.78', ' 90.1', '1.ab', 'INF', '1,000', '-1.5', "1\v", "1\f", "1\0",
    '9223372036854775807', '9223372036854775808', '1e-999', '0e3', '0e0',
    9.223372036854776e18, -9.223372036854778e18];
$rows = [];
foreach ([[], ...array_map(fn ($item) => ['field' => $item], $cases)] as $fields) {
    $input = new class($fields) {
        use InteractsWithData;
        public function __construct(private array $fields) {}
        public function all($keys = null) { return $this->fields; }
        protected function data($key = null, $default = null) {
            return array_key_exists($key, $this->fields) ? $this->fields[$key] : value($default);
        }
    };
    $row = ['json' => json_encode((object)$fields, JSON_THROW_ON_ERROR | JSON_PRESERVE_ZERO_FRACTION)];
    foreach (['boolean', 'integer', 'float'] as $method) {
        $row[$method] = $input->$method('field');
        $row[$method.'Strict'] = $input->$method('field', null, true);
    }
    $rows[] = $row;
}
if (file_put_contents($argv[2], json_encode($rows, JSON_THROW_ON_ERROR | JSON_PRETTY_PRINT)."\n") === false) {
    throw new RuntimeException("Could not write $argv[2]");
}
