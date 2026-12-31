<?php
require $argv[3];
if (PHP_VERSION !== '8.4.29' || PHP_INT_SIZE !== 8) throw new RuntimeException('Scan fixtures require pinned 64-bit PHP 8.4.29.');
if (hash_file('sha256', (new ReflectionClass(Illuminate\Support\Stringable::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Stringable.php')) throw new RuntimeException('Installed Stringable differs from pin.');
setlocale(LC_CTYPE, 'C');
$rows = [];
function scanCase($input, $format) {
    try {
        $result = (new Illuminate\Support\Stringable($input))->scan($format)->all();
        $row = ['result' => array_map(static fn($value) => match (gettype($value)) {
            'string' => ['bytes' => base64_encode($value)],
            'double' => ['bits' => bin2hex(pack('e', $value))],
            default => $value,
        }, $result)];
    } catch (ValueError $error) { $row = ['error' => $error->getMessage()]; }
    $GLOBALS['rows'][] = ['input' => base64_encode($input), 'format' => base64_encode($format), ...$row];
}
$subjects = ['', ' ', "\t\r\n", 'x', '123', '-123', '+123', '0', '-0', '0x12', '-0x12', '+0x12', '00x12', '08', '0b11', '0XfF', 'ff', '1e2', '1e', '1e+', '1e-', '.5', '-.5', '.', '+.', '+', '-', 'nan', 'INF', '1.234567890123456789e-99', '1e999', '-1e-999', '9223372036854775808', '-9223372036854775809', '18446744073709551615', '18446744073709551616', '-18446744073709551615', '-18446744073709551616', str_repeat('9',100), ' 12 34 tail', 'abc,def', 'é😀', "\xff\xfe", "12\0tail"];
$formats = ['', '%d', '%i', '%o', '%x', '%u', '%f', '%s', '%c', '%n', '%d%n%s', '%f%n%s', '%s%n%c', '%2$d %1$s', '%3$s', '%*s%n%s', 'prefix%d', '%% %d', '%[a-z]%n%s', '%[^,],%s', '%[]-a]', '%[z-a]', '%[-a]', '%[a-]', '%[^]]', '%d %d %s', '%*n%d'];
foreach (['d','D','i','o','x','X','u','f','e','E','g','s','c','[a-z]'] as $conversion)
    foreach (['0','1','2','3','4','62','63','64','100','18446744073709551616'] as $width) $formats[] = '%'.$width.$conversion.'%n%s';
foreach ($subjects as $input) foreach ($formats as $format) scanCase($input, $format);
foreach (['%','%q','%F','%G','%a','%llx','%hhx','%[','%[^','%[]','%0$d','%256$d','%1$d%d','%d%1$d','%1$d%1$s','%*2$d','%999999999999999999999999$d'] as $format) scanCase('123 abc', $format);
foreach (['%d','%i','%u','%f','%s','%c','%n','%[a-z]'] as $format)
    foreach (['l','L','h'] as $modifier) scanCase('123 abc', '%'.$modifier.substr($format,1).'%n%s');
for ($byte = 0; $byte < 256; $byte++) {
    foreach (['%c%n%s','%s%n%s','%[^,]%n%s','%[a-'.chr($byte).']%n%s','%['.chr($byte).'-z]%n%s'] as $format)
        scanCase(chr($byte).'abc', $format);
}
$seed = 0x12345678;
function scanRandom() { return $GLOBALS['seed'] = (1664525 * $GLOBALS['seed'] + 1013904223) & 0xffffffff; }
$alphabet = "0123456789abcdefABCDEFxX+-.eE \t\r\n%,";
for ($i = 0; $i < 4096; $i++) {
    $input = ''; $length = scanRandom() % 80;
    for ($j = 0; $j < $length; $j++) $input .= $alphabet[scanRandom() % strlen($alphabet)];
    scanCase($input, $formats[scanRandom() % count($formats)]);
}
file_put_contents($argv[2], json_encode(['phpVersion' => PHP_VERSION, 'cases' => $rows], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES)."\n");
