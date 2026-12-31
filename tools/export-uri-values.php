<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('URI observations require pinned PHP 8.4.29.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
if (hash_file('sha256',(new \ReflectionClass(\Illuminate\Support\Uri::class))->getFileName()) !== hash_file('sha256',$argv[1].'/Uri.php')) throw new \RuntimeException('Installed Uri differs from pin.');
if (\Composer\InstalledVersions::getReference('league/uri') !== $manifest['dependencies']['league-uri']['commit']) throw new \RuntimeException('Installed League URI differs from pin.');
$events=[]; $depth=0;
function native($value) {
    if ($value instanceof \Carbon\CarbonInterval) return ['type'=>'interval','years'=>$value->years,'months'=>$value->months,'days'=>$value->dayz,'hours'=>$value->hours,'minutes'=>$value->minutes,'seconds'=>$value->seconds,'microseconds'=>$value->microseconds,'invert'=>$value->invert];
    if ($value instanceof \DateTimeInterface) return ['type'=>'date','value'=>$value->format('Y-m-d\\TH:i:s.uP'),'zone'=>$value->getTimezone()->getName(),'unix'=>$value->format('U.u')];
    if ($value instanceof \Ramsey\Uuid\UuidInterface) return ['type'=>'uuid','value'=>$value->toString()];
    if ($value instanceof \Symfony\Component\Uid\Ulid) return ['type'=>'ulid','value'=>(string)$value];
    if ($value instanceof \UnitEnum) return ['type'=>'enum','class'=>get_class($value),'name'=>$value->name,'backing'=>$value instanceof \BackedEnum ? native($value->value) : null];
    if ($value instanceof \Closure && isset($GLOBALS['queryCallbacks'][$value])) return ['type'=>'callback','calls'=>$GLOBALS['queryCallbacks'][$value]];
    if ($value instanceof \Illuminate\Http\Request) return ['type'=>'request','id'=>spl_object_id($value)];
    if ($value instanceof \Illuminate\Support\Fluent) return ['type'=>'fluent','id'=>spl_object_id($value)];
    if ($value instanceof \Illuminate\Support\UriQueryString) return ['type'=>'uri-query','id'=>spl_object_id($value),'raw'=>base64_encode($value->value())];
    if ($value instanceof \Illuminate\Support\Uri) return ['type'=>'uri','id'=>spl_object_id($value),'snapshot'=>snapshot($value)];
    if ($value instanceof \Illuminate\Support\Stringable) return ['type'=>'stringable','raw'=>base64_encode((string)$value)];
    if (is_string($value)) return ['type'=>'bytes','raw'=>base64_encode($value)];
    if ($value instanceof \Illuminate\Support\Collection || is_array($value)) {
        $entries=[]; foreach ($value as $key=>$item) $entries[]=['key'=>(string)$key,'value'=>native($item)];
        return ['type'=>$value instanceof \Illuminate\Support\Collection ? 'collection' : 'array','entries'=>$entries];
    }
    return $value;
}
function snapshot($uri) {
    $GLOBALS['depth']++;
    try {
        $values=[];
        foreach (['authority','scheme','user','password','host','port','origin','path','pathSegments','fragment','value','toHtml','decode','isEmpty','isNotEmpty','jsonSerialize'] as $method) $values[$method]=native($uri->$method());
        $values['userWithPassword']=native($uri->user(true));
        $values['rawPath']=native($uri->getUri()->getPath()); $values['rawQuery']=native($uri->getUri()->getQuery());
        return $values;
    } finally { $GLOBALS['depth']--; }
}
function observe($receiver,$method,$arguments,$invoke) {
    $record=$GLOBALS['depth']++ === 0;
    if (($GLOBALS['uriQueryReplay'] ?? false) && array_any(array_keys($arguments),fn($key)=>is_string($key))) {
        $reflection=new \ReflectionMethod($receiver instanceof \Illuminate\Support\UriQueryString ? \Illuminate\Support\UriQueryString::class : \Illuminate\Support\Uri::class,$method);
        $ordered=[];
        foreach ($reflection->getParameters() as $index=>$parameter) {
            if (array_key_exists($index,$arguments)) $ordered[]=$arguments[$index];
            elseif (array_key_exists($parameter->getName(),$arguments)) $ordered[]=$arguments[$parameter->getName()];
            else $ordered[]=$parameter->getDefaultValue();
        }
        $arguments=$ordered;
    }
    try {
        $result=$invoke();
        if ($record) $GLOBALS['events'][]=['op'=>'call','id'=>spl_object_id($receiver),'method'=>$method,'arguments'=>array_map(native(...),$arguments),'result'=>native($result)];
        return $result;
    } catch (\Throwable $error) {
        if ($record) $GLOBALS['events'][]=['op'=>'call','id'=>spl_object_id($receiver),'method'=>$method,'arguments'=>array_map(native(...),$arguments),'error'=>get_class($error),'message'=>base64_encode($error->getMessage())];
        throw $error;
    } finally { $GLOBALS['depth']--; }
}
class ObservedUriBase extends \Illuminate\Support\Uri {
    public function __construct($uri='') {
        $record=$GLOBALS['depth']===0;
        try {
            parent::__construct($uri);
            if ($record) $GLOBALS['events'][]=['op'=>'new','id'=>spl_object_id($this),'input'=>base64_encode((string)$uri),'snapshot'=>snapshot($this)];
        } catch (\Throwable $error) {
            if ($record) $GLOBALS['events'][]=['op'=>'new','id'=>spl_object_id($this),'input'=>base64_encode((string)$uri),'error'=>get_class($error),'message'=>base64_encode($error->getMessage())];
            throw $error;
        }
    }
}
$names=['authority','scheme','user','password','host','port','origin','path','pathSegments','fragment','withScheme','withUser','withHost','withPort','withPath','withFragment','withoutFragment','toStringable','toHtml','decode','value','toString','isEmpty','isNotEmpty','jsonSerialize','__toString'];
if ($uriQueryReplay ?? false) $names=[...$names,'query','withQuery','withQueryIfMissing','pushOntoQuery','withoutQuery','replaceQuery'];
$declaration='namespace LaravelDotnetReference; class ObservedUri extends ObservedUriBase {';
foreach ($names as $name) {
    $reflection=new \ReflectionMethod(\Illuminate\Support\Uri::class,$name); $return='';
    if ($type=$reflection->getReturnType()) {
        $typeName=$type->getName();
        $return=': '.($type->allowsNull() ? '?' : '').(!$type->isBuiltin() && !in_array($typeName,['static','self','parent'],true) ? '\\' : '').$typeName;
    }
    $args=$name==='__toString' ? '' : '...$arguments'; $invoke=$args==='' ? '[]' : '$arguments';
    if ($name === 'query') { $declaration.='public function query(): \Illuminate\Support\UriQueryString { return observe($this,"query",[],fn()=>new ObservedQuery($this)); }'; continue; }
    $declaration.='public function '.$name.'('.$args.')'.$return.' { return observe($this,"'.$name.'",'.$invoke.',fn()=>parent::'.$name.'(...'.$invoke.')); }';
}
$declaration.='}';eval($declaration);
class Assertions {
    public function expectExceptionObject(\Throwable $error) { $GLOBALS['expectedExceptionObject']=$error; }
    public function expectException($class) { $GLOBALS['expectedDateException']=$class; }
    public function fail($message='Reference assertion failed.') { throw new \RuntimeException($message); }
    public function assertSame($expected,$actual) {
        if ($expected !== $actual) throw new \RuntimeException('Pinned URI equality assertion failed.');
        if ($GLOBALS['uriHookReplay'] ?? false) $GLOBALS['hookAssertions'][]=['expected'=>native($expected),'actual'=>native($actual)];
    }
    public function assertEquals($expected,$actual) { if ($expected != $actual) throw new \RuntimeException('Pinned URI loose equality assertion failed.'); }
    public function assertTrue($value) { $this->assertSame(true,$value); }
    public function assertFalse($value) { $this->assertSame(false,$value); }
    public function assertNull($value) { $this->assertSame(null,$value); }
    public function assertIsFloat($value) { if (!is_float($value)) throw new \RuntimeException('Pinned float assertion failed.'); }
    public function assertCount($count,$value) { $this->assertSame($count,count($value)); }
    public function assertInstanceOf($class,$value) { if (!$value instanceof $class) throw new \RuntimeException('Pinned URI instance assertion failed.'); }
}
class_alias(Assertions::class,'PHPUnit\\Framework\\TestCase');
$trait=str_replace("include_once dirname(__DIR__).'/Fixtures/Enums.php';", "include_once __DIR__.'/Enums.php';",file_get_contents($argv[1].'/TestsInteractsWithDataContract.php'));
file_put_contents($argv[1].'/ReplayUriTrait.php',$trait); require $argv[1].'/ReplayUriTrait.php';
$source=str_replace('use Illuminate\\Support\\Uri;', 'use LaravelDotnetReference\\ObservedUri as Uri;',file_get_contents($argv[1].'/SupportUriTest.php'));
if ($uriFactoriesReplay ?? false) $source=str_replace('new CustomUrlGeneratorResolver','new \\LaravelDotnetReference\\ObservedGenerator',$source);
file_put_contents($argv[1].'/ReplayUriTest.php',$source); require $argv[1].'/ReplayUriTest.php';
if (($uriQueryReplay ?? false) || ($uriFactoriesReplay ?? false)) return;
$methods=['test_is_empty_and_is_not_empty','test_origin','test_without_fragment','test_without_fragment_on_uri_without_fragment','test_to_stringable','test_path_segments','test_backslashes_delimiting_the_authority_are_parsed_like_browsers','test_backslashes_outside_the_authority_are_not_normalized','test_backslashes_in_non_special_scheme_authority_are_not_normalized'];
$cases=[];
foreach ($methods as $method) {
    $rows=$method==='test_backslashes_delimiting_the_authority_are_parsed_like_browsers' ? \Illuminate\Tests\Support\SupportUriTest::authorityBackslashProvider() : [[]];
    foreach ($rows as $arguments) {
        $events=[]; (new \Illuminate\Tests\Support\SupportUriTest)->$method(...$arguments); $cases[]=['source'=>$method,'events'=>$events];
    }
}
$inputs=['','/','relative/path','../a/./b','//Example.COM/path','http://example.com','HTTPS://A.COM:443/a/../b','http://a:80','http://a:0','http://a:65535','http://a:65536','http://a:','https://user:pass@a:8080/x?y=z#f','https://@a','https://user:@a','https://:pass@a','https://a?','https://a#','https://a?#','https://a?q=a+b#x%20y','https://a/a%2fb/%7e/%zz','https://a/a b?x=a b#c d','http://[::1]:80/path','http://[FE80::1%25eth0]/','mailto:x@y.z','file:///etc/hosts','data:text/plain,hello','urn:isbn:0451450523','foo:a/b','foo://a/b','https://é.example/é?é=😀#ß','https://faß.de','https://例え.テスト','https://a./','http://127.0.0.1/','http://0177.0.0.1/','http://0x7f000001/','http://123/','https://a//b///','https://a/a\\b?x=\\#\\'," https://a ","http://a\n/b",'https://a?x=%FF','https://a/%FF'];
foreach (range(0,255) as $byte) { $inputs[]='https://example.com/a'.chr($byte).'b?q='.chr($byte).'#'.chr($byte); $inputs[]='https://u'.chr($byte).'p@example.com/'; }
foreach (\League\Uri\UriScheme::cases() as $scheme) foreach (['','/path','//example.com','//example.com/path','//user:pass@example.com:8080/path?x=1#f'] as $tail) $inputs[]=$scheme->value.':'.$tail;
$inputs=[...$inputs,'http://%65Xample.com/','http://%2f/','http://%FF/','http://a%zz/','http://a%/','http://[v1.example]/','http://[vF.ABC:xyz]/','http://[v4.example]/','file:///C|/Windows','file://localhost/etc/hosts','data:bad,body','data:,body','data:text/plain;base64,aGVsbG8=','data:text/plain;base64,***','data:text/plain;bad,body','data:text/plain;charset=,body','data:text/plain;a=b,body','mailto:?to=user@example.com','mailto:user@example.com?subject=hello%20world','blob:https://A.com/00000000-0000-4000-8000-000000000000','urn:a:test','urn:example:test?+r?=q#fragment','https://example.com/?=%FF','https://example.com/?&=%FF&&'];
foreach ($inputs as $input) {
    $events=[];try { new ObservedUri($input); } catch (\Throwable) { }
    $cases[]=['source'=>'matrix','events'=>$events];
}
$changes=[['withScheme',['http']],['withScheme',['HTTPS']],['withScheme',['']],['withHost',['é.example']],['withHost',['[::1]']],['withHost',['']],['withPort',[80]],['withPort',[443]],['withPort',[0]],['withPort',[65536]],['withPort',[-1]],['withPort',[null]],['withUser',['user','pass']],['withUser',['','']],['withUser',[null,'pass']],['withUser',[null]],['withUser',['é','ß']],['withPath',['']],['withPath',['//two/slashes']],['withPath',['a b/é']],['withPath',["\xff"]],['withFragment',['']],['withFragment',['#?/é']],['withoutFragment',[]]];
foreach (['','https://user:pass@example.com:8080/a?b=c#f','/relative'] as $input) foreach ($changes as [$method,$arguments]) {
    $events=[]; $uri=new ObservedUri($input);
    try { $uri->$method(...$arguments); } catch (\Throwable) { }
    $cases[]=['source'=>'component-change','events'=>$events];
}
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'observedMethods'=>$names,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
