<?php
namespace LaravelDotnetReference;
$uriQueryReplay=true;
require __DIR__.'/export-uri-values.php';
foreach ([\Illuminate\Support\UriQueryString::class=>'UriQueryString.php',\Illuminate\Support\Traits\InteractsWithData::class=>'InteractsWithData.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== hash_file('sha256',$argv[1].'/'.$file)) throw new \RuntimeException('Installed query data source differs from pin: '.$class);
$queryPin=$manifest['fixtures']['uri-query']['files']['QueryString.php'];
if (hash_file('sha256',(new \ReflectionClass(\League\Uri\QueryString::class))->getFileName()) !== $queryPin) throw new \RuntimeException('Installed query parser differs from pin.');
$queryCallbacks=new \WeakMap;
function queryArguments($arguments) {
    foreach ($arguments as &$argument) {
        if (!$argument instanceof \Closure) continue;
        $original=$argument;
        $wrapper=function (...$args) use ($original,&$wrapper) {
            $result=$original(...$args);
            $GLOBALS['queryCallbacks'][$wrapper]=[...$GLOBALS['queryCallbacks'][$wrapper],['arguments'=>array_map(native(...),$args),'result'=>native($result)]];
            return $result;
        };
        $GLOBALS['queryCallbacks'][$wrapper]=[]; $argument=$wrapper;
    }
    return $arguments;
}
$queryNames=['all','get','decode','value','toArray','__toString','has','exists','missing','hasAny','filled','isNotFilled','anyFilled','string','str','integer','float','boolean','clamp','only','except','array','collect','whenHas','whenFilled','whenMissing'];
if ($uriIdentifierReplay ?? false) $queryNames=[...$queryNames,'uuid','ulid','enum','enums','whenEnum'];
if ($uriDateReplay ?? false) $queryNames=[...$queryNames,'date'];
if ($uriIntervalReplay ?? false) $queryNames=[...$queryNames,'interval'];
$declaration='namespace LaravelDotnetReference; class ObservedQuery extends \\Illuminate\\Support\\UriQueryString {';
foreach ($queryNames as $name) {
    $reflection=new \ReflectionMethod(\Illuminate\Support\UriQueryString::class,$name); $return='';
    if ($type=$reflection->getReturnType()) $return=': '.($type->allowsNull() && $type->getName() !== 'mixed' ? '?' : '').(!$type->isBuiltin() ? '\\' : '').$type->getName();
    $args=$name==='__toString' ? '' : '...$arguments'; $invoke=$args==='' ? '[]' : '$arguments';
    $prepare=$args==='' ? '' : '$arguments=queryArguments($arguments);';
    $declaration.='public function '.$name.'('.$args.')'.$return.' { '.$prepare.'return observe($this,"'.$name.'",'.$invoke.',fn()=>parent::'.$name.'(...'.$invoke.')); }';
}
$declaration.='}'; eval($declaration);
if ($uriIdentifierReplay ?? false) return;
$methods=['test_basic_uri_interactions','test_complicated_query_string_parsing','test_uri_building','test_complicated_query_string_manipulation','test_query_strings_with_dots_can_be_replaced_or_merged_consistently','test_query_strings_with_asterisks_are_treated_as_literal_keys','test_with_query_if_missing_treats_asterisks_as_literal_keys','test_decoding_the_entire_uri','test_decoding_the_entire_uri_preserves_the_fragment','test_with_query_if_missing','test_with_query_prevents_empty_query_string','test_exists_method','test_has_method','test_has_any_method','test_filled_method','test_is_not_filled_method','test_any_filled_method','test_missing_method','test_array_method','test_collect_method','test_only_method','test_except_method','test_str_method','test_string_method','test_boolean_method','test_integer_method','test_float_method','test_clamp_method','test_when_has_method','test_when_filled_method','test_when_missing_method'];
$cases=[];
foreach ($methods as $method) {
    $events=[]; (new \Illuminate\Tests\Support\SupportUriTest)->$method(); $cases[]=['source'=>$method,'events'=>$events];
}
$inputs=['','flag','a=1&a=2','a[b]=one&a[c]=two','a.b=literal&a[b]=nested','a[]=one&a[]=two','a[-2]=one&a[5]=two','a[*]=literal&*=root','a[{first}]=literal&a[{last}]=last','a[0][b]=one&a[1][c]=two','a[0][b][x]=one&a[1][b][y]=two','a=%FF','a=0','a=%20%20','a=on','a=1e3','a=078','a=1.5','a=1ab','a=+5'];
$reads=[['all',[]],['all',['0']],['all',[['a.b','missing']]],['get',[]],['get',['a']],['get',['a.b','fallback']],['get',['a.*.b','fallback']],['get',['a.*.b.*','fallback']],['get',['a.{first}']],['get',['a.{last}']],['get',['a.\\*']],['get',['a.\\{first}']],['get',['\\*']],['has',['a.b']],['has',['*']],['only',[['a.b','a.*.b','missing']]],['except',[['a.b','missing']]],['array',['a']],['collect',['a']],['string',['a','fallback',true]],['integer',['a',null,true]],['integer',['a']],['float',['a',null,true]],['float',['a']],['boolean',['a',null,true]],['boolean',['a']],['clamp',['a',1,10,3]],['filled',['a']],['hasAny',[[]]],['has',[[]]]];
foreach ($inputs as $input) foreach ($reads as [$method,$arguments]) {
    $events=[]; $query=(new ObservedUri('https://example.com/?'.$input))->query(); try { $query->$method(...$arguments); } catch (\Throwable) {}
    $cases[]=['source'=>'query-access','events'=>$events];
}
foreach (range(0,255) as $byte) foreach (['string','integer','float','boolean','filled'] as $method) {
    $events=[]; $query=(new ObservedUri('https://example.com/?a='.rawurlencode(chr($byte))))->query(); $query->$method('a');
    $cases[]=['source'=>'query-byte-access','events'=>$events];
}
$updates=[[],['a'=>'new'],['a.b'=>'nested'],['a.*'=>'literal'],['*'=>'literal'],['a'=>null],['a'=>true,'b'=>false],['a'=>['x','y']],['a'=>[-2=>'negative',5=>'positive','name'=>'value']],['a'=>"\xff",'b'=>'é+ space&='],['0'=>'zero','01'=>'leading','-1'=>'negative']];
foreach ([...$inputs,'a[%FF]=%80','%FF=one'] as $input) {
    foreach ($updates as $update) foreach (['withQuery','replaceQuery','withQueryIfMissing'] as $method) {
        $events=[]; $uri=new ObservedUri('https://example.com/?'.$input.'#fragment'); $changed=$uri->$method($update); $uri->value(); $changed->value();
        $cases[]=['source'=>'query-update','events'=>$events];
    }
    foreach (['a','a.b','a.*','*','missing'] as $key) {
        $events=[]; $uri=new ObservedUri('https://example.com/?'.$input.'#fragment'); $uri->withoutQuery([$key]);
        $cases[]=['source'=>'query-remove','events'=>$events];
    }
    foreach (['new',"\xff",null,['one','two'],['x'=>'named',3=>'number'],['one','one'],[true,false,1,0,'1','0'],[['a'],['b']]] as $value) {
        $warnings=[];
        set_error_handler(function ($level,$message) use (&$warnings) {
            if ($level !== E_WARNING || $message !== 'Array to string conversion') throw new \ErrorException($message,0,$level);
            $warnings[]=$message; return true;
        });
        try { $events=[]; $uri=new ObservedUri('https://example.com/?'.$input.'#fragment'); $uri->pushOntoQuery('a',$value); }
        finally { restore_error_handler(); }
        $cases[]=['source'=>'query-push','events'=>$events,'referenceWarnings'=>$warnings];
    }
}
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'observedMethods'=>[...$names,...$queryNames],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
