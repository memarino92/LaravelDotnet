<?php
namespace LaravelDotnetReference;
$uriFactoriesReplay=true; $uriHookReplay=true;
require __DIR__.'/export-uri-values.php';
$generatorCalls=[];
$definition='namespace LaravelDotnetReference; class ObservedGenerator extends \\Illuminate\\Tests\\Support\\CustomUrlGeneratorResolver {';
foreach (['to','route','signedRoute','temporarySignedRoute','action'] as $method)
    $definition.='public function '.$method.'(...$arguments) { $result=parent::'.$method.'(...$arguments); $GLOBALS["generatorCalls"][]=["method"=>"'.$method.'","arguments"=>array_map(native(...),$arguments),"result"=>native($result)]; return $result; }';
$definition.='}'; eval($definition);
$cases=[]; $events=[]; $hookAssertions=[];
(new \Illuminate\Tests\Support\SupportUriTest)->test_can_build_special_urls();
$cases[]=['source'=>'test_can_build_special_urls','generatorCalls'=>$generatorCalls,'assertions'=>$hookAssertions];
foreach (['to','route','signedRoute','temporarySignedRoute','action'] as $method) {
    $arguments=match($method) { 'to'=>['path'], 'temporarySignedRoute'=>['name',123], default=>['name'] };
    $generatorCalls=[]; $uri=ObservedUri::$method(...$arguments);
    $cases[]=['source'=>'factory-defaults','method'=>$method,'arguments'=>array_map(native(...),$arguments),'generatorCalls'=>$generatorCalls,'value'=>native($uri->value())];
}
foreach ([[],null,'scalar',[1,2],['name'=>'value','tags'=>['one','two']]] as $parameters) foreach ([true,false] as $absolute) {
    foreach (['route','signedRoute','temporarySignedRoute','action'] as $method) {
        $arguments=match($method) { 'route'=>['name',$parameters,$absolute], 'signedRoute'=>['name',$parameters,123,$absolute], 'temporarySignedRoute'=>['name',456,$parameters,$absolute], 'action'=>[['Controller','method'],$parameters,$absolute] };
        $generatorCalls=[]; $uri=ObservedUri::$method(...$arguments);
        $cases[]=['source'=>'factory-forwarding','method'=>$method,'arguments'=>array_map(native(...),$arguments),'generatorCalls'=>$generatorCalls,'value'=>native($uri->value())];
    }
}
foreach ([\Illuminate\Tests\Support\Fixtures\TestStringBackedEnum::A,null,0] as $name) foreach ([null,'',0,123,-1] as $expiration) {
    $arguments=[$name,['key'=>'value'],$expiration,false];
    $generatorCalls=[]; $uri=ObservedUri::signedRoute(...$arguments);
    $cases[]=['source'=>'factory-name-expiration','method'=>'signedRoute','arguments'=>array_map(native(...),$arguments),'generatorCalls'=>$generatorCalls,'value'=>native($uri->value())];
}
file_put_contents($argv[2],json_encode(['originalMethods'=>['test_can_build_special_urls'],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
