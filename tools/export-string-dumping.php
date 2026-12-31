<?php
namespace LaravelDotnetReference;
require $argv[3];
$manifest = json_decode(file_get_contents(__DIR__.'/upstream.json'), true, flags: JSON_THROW_ON_ERROR);
if (\Composer\InstalledVersions::getReference('symfony/var-dumper') !== $manifest['dependencies']['symfony-var-dumper']['commit']) throw new \RuntimeException('Installed VarDumper differs from pin.');
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Dump observations require pinned PHP 8.4.29.');
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Stringable::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Stringable.php')) throw new \RuntimeException('Installed Stringable differs from pin.');
function native($value) {
    if (is_string($value)) return ['type'=>'bytes','raw'=>base64_encode($value)];
    if (is_array($value)) return ['type'=>'array','entries'=>array_map(static fn($key,$value)=>['key'=>(string)$key,'value'=>native($value)], array_keys($value), array_values($value))];
    return $value;
}
$cases = []; $captured = [];
class ObservedVarDumper extends \Symfony\Component\VarDumper\VarDumper {
    public static function setHandler(?callable $callable): ?callable {
        return parent::setHandler($callable === null ? null : static function($value,$label) use ($callable) {
            $GLOBALS['captured'][] = ['value'=>native($value),'label'=>$label];
            return $callable($value,$label);
        });
    }
}
class ObservedStringable extends \Illuminate\Support\Stringable {
    public function dump(...$arguments) {
        $GLOBALS['captured'] = [];
        $result = parent::dump(...$arguments);
        $GLOBALS['cases'][] = ['source'=>'original','raw'=>base64_encode($this->value),'arguments'=>array_map(native(...),$arguments),'calls'=>$GLOBALS['captured'],'same'=>$result === $this];
        return $result;
    }
}
class Assertions {
    public function assertSame($expected,$actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned dump assertion failed.'); }
}
class_alias(Assertions::class,'PHPUnit\\Framework\\TestCase');
$replay = str_replace(['use Illuminate\\Support\\Stringable;', 'use Symfony\\Component\\VarDumper\\VarDumper;'], ['use LaravelDotnetReference\\ObservedStringable as Stringable;', 'use LaravelDotnetReference\\ObservedVarDumper as VarDumper;'], file_get_contents($argv[1].'/SupportStringableTest.php'));
file_put_contents($argv[1].'/ReplayDumpTest.php',$replay); require $argv[1].'/ReplayDumpTest.php';
(new \Illuminate\Tests\Support\SupportStringableTest)->testDump();
foreach (['','foo',"é😀","\0a\n", "\xff\xc0\x80"] as $value) foreach ([[],['one'],['one','two'],[null,true,false,123,1.25],[['a'=>1,'b'=>['x',null]]]] as $arguments) {
    $captured = [];
    \Symfony\Component\VarDumper\VarDumper::setHandler(static function($value,$label) { $GLOBALS['captured'][]=['value'=>native($value),'label'=>$label]; });
    $text = new \Illuminate\Support\Stringable($value); $result=$text->dump(...$arguments);
    $cases[]=['source'=>'matrix','raw'=>base64_encode($value),'arguments'=>array_map(native(...),$arguments),'calls'=>$captured,'same'=>$result === $text];
}
\Symfony\Component\VarDumper\VarDumper::setHandler(null);
file_put_contents($argv[2],json_encode(['originalMethods'=>['testDump'],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
