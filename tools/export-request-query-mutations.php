<?php
namespace LaravelDotnetReference;
$requestQueryMutationReplay=true;
require __DIR__.'/export-request-uri.php';
$queries=['','a=one','a=one&z=last','a.b=one&a_b=two','a[]=one&a[]=two','a[-2]=one&a[]=two','a[b=one','a[b][c=one','a[%20]=one','a=%FF','%FF=%FE','10=ten&2=two','nested[one]=first&nested[two]=second','a.b=1&a_b=2&a.b=3','a=é','é=😀',implode('&',array_map(fn($i)=>'k'.$i.'='.$i,range(0,1002))),'a'.str_repeat('[x]',65).'=too-deep','a[9223372036854775807]=one&a[]=two'];
foreach (range(0,255) as $byte) $queries[]='a='.rawurlencode(chr($byte)).'&'.rawurlencode(chr($byte)).'=v';
foreach ($queries as $query) {
    foreach ([[],['a'=>'changed'],['page'=>2],['a'=>null],['a'=>['one','two']],['nested'=>['new'=>'value']],['0'=>'zero','1'=>'one'],['a'=>"\xff",'unicode'=>'é'],['a.b'=>'literal','bools'=>[true,false,null]]] as $changes) {
        $events=[];$request=ObservedUriRequest::create('https://example.com/?'.$query);$request->fullUrlWithQuery($changes);
        $cases[]=['source'=>'query-additions','events'=>$events];
    }
    foreach (['a','missing','a.b','a_b','nested.one','nested','*'] as $key) {
        $events=[];$request=ObservedUriRequest::create('https://example.com/path?'.$query);$request->fullUrlWithoutQuery($key);
        $cases[]=['source'=>'query-removals','events'=>$events];
    }
}
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
