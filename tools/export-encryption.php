<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Encryption observations require pinned PHP 8.4.29.');
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Encryption\Encrypter::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Encrypter.php')) throw new \RuntimeException('Installed Encrypter differs from pin.');
$entropy = 0; $events = []; $depth = 0; $serializedValues = false;
// Deterministic entropy exists only in this reference-export process, never in framework runtime code.
function referenceBytes($length) {
    $value = '';
    while (strlen($value) < $length) $value .= hash('sha256', 'LaravelDotnet encryption reference '.($GLOBALS['entropy']++), true);
    return substr($value,0,$length);
}
eval('namespace Illuminate\\Encryption; function random_bytes($length) { return \\LaravelDotnetReference\\referenceBytes($length); }');
function native($value) {
    if ($value instanceof \Illuminate\Encryption\Encrypter) return ['type'=>'encrypter','id'=>spl_object_id($value)];
    if ($value instanceof ReferenceCustom) return ['type'=>'custom','name'=>get_class($value),'raw'=>base64_encode($value->serialize())];
    if ($GLOBALS['serializedValues'] && (is_array($value) || is_object($value))) return ['type'=>'serialized','raw'=>base64_encode(serialize($value))];
    if (is_string($value)) return ['type'=>'bytes','raw'=>base64_encode($value)];
    if (is_float($value)) return ['type'=>'float','bits'=>base64_encode(pack('e',$value))];
    if (is_array($value)) return ['type'=>'array','entries'=>array_map(static fn($key,$value)=>['key'=>(string)$key,'value'=>native($value)],array_keys($value),array_values($value))];
    return $value;
}
class ReferenceEnvelope {
    public $visible = 'visible';
    protected $hidden = 'hidden';
    private $secret = "secret\0bytes";
}
enum ReferenceState { case Ready; }
class ReferenceCustom implements \Serializable {
    public string $data = '';
    public function serialize(): string { return $this->data; }
    public function unserialize(string $data): void { $this->data = $data; }
    public function __serialize(): array { return ['data'=>$this->data]; }
    public function __unserialize(array $data): void { $this->data=$data['data']; }
}
function observe($id,$method,$arguments,$invoke) {
    $record = $GLOBALS['depth']++ === 0;
    try {
        $result = $invoke();
        if ($record) $GLOBALS['events'][]=['id'=>$id,'method'=>$method,'arguments'=>array_map(native(...),$arguments),'result'=>native($result)];
        return $result;
    } catch (\Throwable $error) {
        if ($record) $GLOBALS['events'][]=['id'=>$id,'method'=>$method,'arguments'=>array_map(native(...),$arguments),'error'=>get_class($error),'message'=>$error->getMessage()];
        throw $error;
    } finally { $GLOBALS['depth']--; }
}
class ObservedEncrypter extends \Illuminate\Encryption\Encrypter {
    public function __construct($key,$cipher='aes-128-cbc') { observe(spl_object_id($this),'new',[$key,$cipher],function()use($key,$cipher){parent::__construct($key,$cipher);return $this;}); }
    public function encrypt($value,$serialize=true) { return observe(spl_object_id($this),'encrypt',[$value,$serialize],fn()=>parent::encrypt($value,$serialize)); }
    public function encryptString($value) { return observe(spl_object_id($this),'encryptString',[$value],fn()=>parent::encryptString($value)); }
    public function decrypt($value,$unserialize=true) { return observe(spl_object_id($this),'decrypt',[$value,$unserialize],fn()=>parent::decrypt($value,$unserialize)); }
    public function decryptString($value) { return observe(spl_object_id($this),'decryptString',[$value],fn()=>parent::decryptString($value)); }
    public function previousKeys(array $keys) { return observe(spl_object_id($this),'previousKeys',[$keys],fn()=>parent::previousKeys($keys)); }
    public function getKey() { return observe(spl_object_id($this),'getKey',[],fn()=>parent::getKey()); }
    public function getAllKeys() { return observe(spl_object_id($this),'getAllKeys',[],fn()=>parent::getAllKeys()); }
    public function getPreviousKeys() { return observe(spl_object_id($this),'getPreviousKeys',[],fn()=>parent::getPreviousKeys()); }
    public static function supported($key,$cipher) { return observe(null,'supported',[$key,$cipher],fn()=>parent::supported($key,$cipher)); }
    public static function generateKey($cipher) { return observe(null,'generateKey',[$cipher],fn()=>parent::generateKey($cipher)); }
    public static function appearsEncrypted($value) { return observe(null,'appearsEncrypted',[$value],fn()=>parent::appearsEncrypted($value)); }
}
class Assertions {
    public $expected = null; public $message = null;
    public function assertSame($expected,$actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned encryption equality assertion failed.'); }
    public function assertNotSame($expected,$actual) { if ($expected === $actual) throw new \RuntimeException('Pinned encryption inequality assertion failed.'); }
    public function assertTrue($actual) { $this->assertSame(true,$actual); }
    public function assertFalse($actual) { $this->assertSame(false,$actual); }
    public function assertEmpty($actual) { if (!empty($actual)) throw new \RuntimeException('Expected empty encryption field.'); }
    public function assertNotEmpty($actual) { if (empty($actual)) throw new \RuntimeException('Expected nonempty encryption field.'); }
    public function expectException($class) { $this->expected=$class; }
    public function expectExceptionObject($error) { $this->expected=get_class($error); $this->message=$error->getMessage(); }
}
class_alias(Assertions::class,'PHPUnit\\Framework\\TestCase');
$source=file_get_contents($argv[1].'/EncrypterTest.php');
$source=str_replace('use Illuminate\\Encryption\\Encrypter;', 'use LaravelDotnetReference\\ObservedEncrypter as Encrypter;'."\n".'use function LaravelDotnetReference\\referenceBytes as random_bytes;', $source);
file_put_contents($argv[1].'/ReplayEncrypterTest.php',$source);require $argv[1].'/ReplayEncrypterTest.php';
$methods=array_values(array_filter(get_class_methods(\Illuminate\Tests\Encryption\EncrypterTest::class),static fn($method)=>str_starts_with($method,'test')));
$cases=[];
foreach ($methods as $method) {
    $arguments=$method === 'testTamperedPayloadWillGetRejected' ? \Illuminate\Tests\Encryption\EncrypterTest::provideTamperedData() : [[]];
    foreach ($arguments as $parameters) {
        $events=[]; $entropy=0; mt_srand(53412);
        $test=new \Illuminate\Tests\Encryption\EncrypterTest;
        try { $test->$method(...$parameters); if ($test->expected !== null) throw new \RuntimeException('Expected encryption exception was not thrown.'); }
        catch (\Throwable $error) {
            if ($test->expected === null || !$error instanceof $test->expected || $test->message !== null && $error->getMessage() !== $test->message) throw $error;
        }
        $cases[]=['source'=>$method,'events'=>$events];
    }
}
foreach (['aes-128-cbc','aes-256-cbc','aes-128-gcm','aes-256-gcm'] as $cipher) {
    foreach (['', 'foo', "a\0b", "é😀", "\xff\xc0\x80", str_repeat('a',1000), null, false, true, 123, PHP_INT_MIN, PHP_INT_MAX, 1.25, 0.0, -0.0, 1.0e-5, 1.0e-4, 1.0e-6, 1.0e-7, 1.0e14, 1.0e15, 1.0e16, 1.0e17, 1.0e20, 1.0e21, INF, -INF, NAN, PHP_FLOAT_MIN, PHP_FLOAT_MAX, 5.0e-324, ['foo'=>'bar','nested'=>[null,true,17,'é']], [0=>'zero','01'=>'leading zero','-1'=>'negative',PHP_INT_MAX=>'max key']] as $value) {
        $events=[]; $entropy=0;
        $encrypter=new ObservedEncrypter(str_repeat('k',str_contains($cipher,'256') ? 32 : 16),$cipher);
        $payload=$encrypter->encrypt($value);$encrypter->decrypt($payload);
        if (is_string($value)) { $payload=$encrypter->encryptString($value);$encrypter->decryptString($payload); }
        $encrypter->getKey();$encrypter->getAllKeys();$encrypter->getPreviousKeys();
        $cases[]=['source'=>'matrix','events'=>$events];
    }
}
$serializedValues = true;
$object = new ReferenceEnvelope;
$shared = 'shared'; $other = 'other';
$aliases = [&$shared,&$shared,&$other,&$other];
$cycle = []; $cycle['self'] = &$cycle;
$objectCycle = new \stdClass; $objectCycle->self = $objectCycle;
$objectAliases = [$object,$object,&$shared,&$shared];
$values = [$object, $objectCycle, $objectAliases, $aliases, $cycle, ReferenceState::Ready, ["\xff"=>'binary key',"é"=>"\xff",'nested'=>["\x80"=>null]], [0=>[1=>[2=>true]]]];
foreach (['aes-128-cbc','aes-256-cbc','aes-128-gcm','aes-256-gcm'] as $cipher) foreach ($values as $value) {
    $events=[]; $entropy=0;
    $encrypter=new ObservedEncrypter(str_repeat('k',str_contains($cipher,'256') ? 32 : 16),$cipher);
    $payload=$encrypter->encrypt($value); $encrypter->decrypt($payload);
    $cases[]=['source'=>'serialized-values','events'=>$events];
}
$customName=ReferenceCustom::class;
$serializedInputs=['S:1:"\\61";', 'S:2:"\\e9x";', 'i:+1;', 'i: 1;', 'i:1 ;', 'i:9223372036854775808;', 'i:-9223372036854775809;', 'd:1,2;', 'd:1e999;', 'd:nan;', 'b:2;', 's:1:"a";trailing', 'a:1:{i:0;r:1;}', 's:10:"short";', 'C:'.strlen($customName).':"'.$customName.'":3:{'."\xff\0}".'}'];
foreach ([4095,4096,4097] as $level) $serializedInputs[]=str_repeat('a:1:{i:0;',$level).'b:1;'.str_repeat('}',$level);
foreach ($serializedInputs as $input) {
    $events=[]; $entropy=0; $warnings=[];
    set_error_handler(static function($severity,$message) use (&$warnings) { $warnings[]=$message; return true; });
    try { $encrypter=new ObservedEncrypter(str_repeat('k',16)); $payload=$encrypter->encryptString($input); $encrypter->decrypt($payload); }
    finally { restore_error_handler(); }
    $cases[]=['source'=>'serialized-input','events'=>$events,'warnings'=>$warnings];
}
$serializedValues=false;
foreach (['{"iv":"\\ud800","value":"","mac":""}', '{"iv":"","value":"","mac":"","extra":"\\ud800"}', "{\"iv\":\"\",\"value\":\"\",\"mac\":\"\",\"extra\":\"\xff\"}", '{"iv":123,"value":false,"mac":{}}', '{"iv":null,"value":"","mac":""}', '[]', 'null'] as $json) {
    $events=[]; $encrypter=new ObservedEncrypter(str_repeat('k',16)); $payload=base64_encode($json);
    ObservedEncrypter::appearsEncrypted($payload);
    try { $encrypter->decrypt($payload); } catch (\Illuminate\Contracts\Encryption\DecryptException) { }
    $cases[]=['source'=>'payload-json','events'=>$events];
}
foreach (['aes-128-cbc','AES-128-GCM','aes-256-cbc','AES-256-GCM','unknown'] as $cipher) {
    $events=[]; $entropy=0;
    $key=ObservedEncrypter::generateKey($cipher); ObservedEncrypter::supported($key,$cipher);
    $cases[]=['source'=>'key-generation','events'=>$events];
}
file_put_contents($argv[2],json_encode(['phpVersion'=>PHP_VERSION,'originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
