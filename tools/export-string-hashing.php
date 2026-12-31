<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Hash observations require pinned PHP 8.4.29.');
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Stringable::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Stringable.php')) throw new \RuntimeException('Installed Stringable differs from pin.');
$cases = [];
function recordHash($value, $algorithm, $source = 'matrix') {
    try { $result = (string) (new \Illuminate\Support\Stringable($value))->hash($algorithm); }
    catch (\ValueError $error) {
        $GLOBALS['cases'][] = ['source'=>$source, 'raw'=>base64_encode($value), 'algorithm'=>$algorithm, 'error'=>'algorithm'];
        return null;
    }
    $GLOBALS['cases'][] = ['source'=>$source, 'raw'=>base64_encode($value), 'algorithm'=>$algorithm, 'result'=>$result];
    return $result;
}
class ObservedHash extends \Illuminate\Support\Stringable {
    public function hash(string $algorithm) {
        $result = parent::hash($algorithm);
        $GLOBALS['cases'][] = ['source'=>'original', 'raw'=>base64_encode($this->value), 'algorithm'=>$algorithm, 'result'=>(string) $result];
        return $result;
    }
}
class Assertions {
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned hash assertion failed.'); }
}
class_alias(Assertions::class, 'PHPUnit\\Framework\\TestCase');
require $argv[1].'/SupportStringableTest.php';
$test = new class extends \Illuminate\Tests\Support\SupportStringableTest {
    protected function stringable($string = '') { return new ObservedHash($string); }
};
$test->testHash();
$algorithms = hash_algos();
$subjects = ['', 'foo', 'foobar', 'foobarbaz', "a\0b", "é😀", "\xff\xc0\x80", implode('', array_map(chr(...), range(0,255)))];
foreach ([1,3,4,7,8,15,16,17,31,32,33,55,56,57,63,64,65,111,112,113,127,128,129,239,240,241,255,256,257,511,512,513,1023,1024,1025,2048,4096] as $length) {
    $bytes = '';
    for ($index=0; $index<$length; $index++) $bytes .= chr(($index*73 + intdiv($index,7)*19 + 127) & 255);
    $subjects[] = $bytes;
}
foreach ($algorithms as $algorithm) {
    foreach ($subjects as $input) recordHash($input, $algorithm);
    recordHash('foo', strtoupper($algorithm));
}
foreach (['', 'sha-256', ' sha256', 'sha256 ', "sha256\0x", 'not-an-algorithm'] as $algorithm) recordHash('foo', $algorithm);
file_put_contents($argv[2], json_encode(['phpVersion'=>PHP_VERSION, 'originalMethods'=>['testHash'], 'algorithms'=>$algorithms, 'cases'=>$cases], JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
