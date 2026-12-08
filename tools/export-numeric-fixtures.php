<?php

use Illuminate\Validation\Concerns\ValidatesAttributes;

require $argv[1].'/ValidatesAttributes.php';
$validator = new class { use ValidatesAttributes; };

// ValidationValidatorTest covers numbers and numeric strings in strict and loose mode.
// Keep the original JSON spelling to distinguish integers, floats, exponents, and strings.
$inputs = [
    'null', 'true', 'false', '0', '-0', '1', '-1', '1.0', '0.1', '1.23', '1e3', '1e14',
    '9223372036854775807', '9223372036854775808', '[]', '{}', '"asdad"', '"1"', '"-1"',
    '"1.23"', '"+0"', '"001"', '"-01"', '" 42 "', '"1e3"', '".5"', '"1."', '"1,234"',
    '"9223372036854775807"', '"9223372036854775808"', '"1\u000b"', '"1\f"', '"1\u0000"',
];
$rows = [];
foreach ($inputs as $json) {
    $value = json_decode($json, true, flags: JSON_THROW_ON_ERROR);
    $rows[] = [
        'input' => $json,
        'integer' => $validator->validateInteger('value', $value),
        'integer:strict' => $validator->validateInteger('value', $value, ['strict']),
        'numeric' => $validator->validateNumeric('value', $value, []),
        'numeric:strict' => $validator->validateNumeric('value', $value, ['strict']),
    ];
}
$json = json_encode($rows, JSON_PRETTY_PRINT | JSON_THROW_ON_ERROR);
if (file_put_contents($argv[2], $json."\n") === false) {
    throw new RuntimeException("Could not write $argv[2]");
}
