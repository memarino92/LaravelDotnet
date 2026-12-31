<?php
namespace LaravelDotnetReference;
$uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
foreach ([\Illuminate\Http\Request::class=>'Request.php',\Illuminate\Http\Concerns\InteractsWithInput::class=>'InteractsWithInput.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== hash_file('sha256',$argv[1].'/'.$file)) throw new \RuntimeException('Installed request source differs from pin: '.$class);
$warnings=[];
set_error_handler(function ($level,$message) use (&$warnings) {
    if ($level !== E_DEPRECATED || !(str_starts_with($message,'Implicit conversion from float') || str_contains($message,'Passing null to parameter #1'))) throw new \ErrorException($message,0,$level);
    $warnings[]=$message; return true;
});
class ObservedEnumRequest extends \Illuminate\Http\Request {
    public function __construct($attributes=[]) { parent::__construct($attributes); $GLOBALS['events'][]=['op'=>'new-request','id'=>spl_object_id($this),'attributes'=>native($attributes)]; }
    public function enum(...$arguments) { $arguments=queryArguments($arguments); return observe($this,'enum',$arguments,fn()=>parent::enum(...$arguments)); }
    public function enums(...$arguments) { return observe($this,'enums',$arguments,fn()=>parent::enums(...$arguments)); }
    public function whenEnum(...$arguments) { $arguments=queryArguments($arguments); return observe($this,'whenEnum',$arguments,fn()=>parent::whenEnum(...$arguments)); }
}
$source=str_replace('use Illuminate\\Http\\Request;', 'use LaravelDotnetReference\\ObservedEnumRequest as Request;',file_get_contents($argv[1].'/HttpRequestTest.php'));
file_put_contents($argv[1].'/ReplayRequestEnumsTest.php',$source); require $argv[1].'/ReplayRequestEnumsTest.php';
$methods=['testEnumMethod','testEnumsMethod','testWhenEnumMethod']; $cases=[];
foreach ($methods as $method) { $events=[]; (new \Illuminate\Tests\Http\HttpRequestTest)->$method(); $cases[]=['source'=>$method,'events'=>$events]; }
enum NumericTextEnum: string { case Zero="0"; case One="1"; case MinusOne="-1"; }
$values=[null,'',' ','0','1','-1','1.5','1e0','01','A','B','a','invalid',false,true,0,1,-1,1.5,-1.5,[],['A'],['named'=>'A'],[null],[false,true,1.5],[['nested'=>'A']],"\xff",'9223372036854775808','-9223372036854775808.5'];
foreach ($values as $value) foreach ([\Illuminate\Tests\Support\Fixtures\TestStringBackedEnum::class,\Illuminate\Tests\Support\Fixtures\TestIntegerBackedEnum::class,\Illuminate\Tests\Support\Fixtures\TestEmptyStringBackedEnum::class,\Illuminate\Tests\Support\Fixtures\TestEnum::class,NumericTextEnum::class] as $type) foreach (['enum','enums'] as $method) {
    $events=[]; $data=new ObservedEnumRequest(['nested'=>['value'=>$value]]);
    try { $data->$method('nested.value',$type); } catch (\Throwable) {}
    $cases[]=['source'=>'request-enum-values','events'=>$events];
}
restore_error_handler();
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'referenceWarnings'=>$warnings,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
