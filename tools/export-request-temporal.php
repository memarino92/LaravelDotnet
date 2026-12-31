<?php
namespace LaravelDotnetReference;
$uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
if (hash_file('sha256',(new \ReflectionClass(\Carbon\Traits\Timestamp::class))->getFileName()) !== $manifest['dependencies']['carbon']['files']['src/Carbon/Traits/Timestamp.php']) throw new \RuntimeException('Installed timestamp source differs from pin.');
foreach ([\Illuminate\Http\Request::class=>'Request.php',\Illuminate\Http\Concerns\InteractsWithInput::class=>'InteractsWithInput.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== hash_file('sha256',$argv[1].'/'.$file)) throw new \RuntimeException('Installed request source differs from pin: '.$class);
date_default_timezone_set('UTC'); $now='2020-02-29T12:34:56.000000+00:00'; \Illuminate\Support\Carbon::setTestNow($now);
$warnings=[];
set_error_handler(function ($level,$message) use (&$warnings) {
    if ($level === E_USER_DEPRECATED && str_starts_with($message, 'createFromFormat() $time parameter will only accept string or integer')) { $warnings[]=$message; return true; }
    if ($level !== E_WARNING || !in_array($message,['Array to string conversion','Object of class Carbon\\CarbonInterval could not be converted to float'],true)) throw new \ErrorException($message,0,$level);
    $warnings[]=$message; return true;
});
class ObservedTemporalRequest extends \Illuminate\Http\Request {
    public function __construct($attributes=[]) {
        parent::__construct($attributes);
        $GLOBALS['events'][]=['op'=>'new-request','id'=>spl_object_id($this),'attributes'=>native($attributes)];
    }
    public function date(...$arguments) { return observe($this,'date',$arguments,fn()=>parent::date(...$arguments)); }
    public function interval(...$arguments) { return observe($this,'interval',$arguments,fn()=>parent::interval(...$arguments)); }
}
$source=str_replace('use Illuminate\\Http\\Request;', 'use LaravelDotnetReference\\ObservedTemporalRequest as Request;',file_get_contents($argv[1].'/HttpRequestTest.php'));
file_put_contents($argv[1].'/ReplayRequestTemporalTest.php',$source); require $argv[1].'/ReplayRequestTemporalTest.php';
$methods=['testDateMethod','testIntervalMethod']; $cases=[];
foreach ($methods as $method) {
    $events=[]; (new \Illuminate\Tests\Http\HttpRequestTest)->$method(); $cases[]=['source'=>$method,'events'=>$events];
}
$values=[null,'',false,true,0,1,-1,1.5,-1.5,1577896225,'1577896225','-1','+1','1.5','-1.5','1e3',' -1.5',' 2020 ',[],['x'],'P1Y2M','1.5 hours',\Carbon\CarbonInterval::hours(2),new \DateTimeImmutable('2020-01-01T12:30:00+03:30'), new \Carbon\CarbonInterval(), \Carbon\CarbonInterval::days(8), \Carbon\CarbonInterval::hours(2)->invert(), \Carbon\CarbonInterval::microseconds(1500), '@foo1e3', '@1.2.3', '@-0.000001', '@0.0000005', '@1 0.5', "@1\xff2", '1e-6', '1e-7', 0.0000005, 0.0000015, -0.0000005, -0.0000015];
foreach ($values as $value) foreach ([['date',['value']],['date',['value',null,'America/Santiago']],['date',['value','U']],['interval',['value']],['interval',['value','minute']]] as [$method,$arguments]) {
    $events=[]; $data=new ObservedTemporalRequest(['value'=>$value]);
    try { $data->$method(...$arguments); } catch (\Throwable) {}
    $cases[]=['source'=>'request-temporal-values','events'=>$events];
}
\Illuminate\Support\Carbon::setTestNow();
restore_error_handler();
file_put_contents($argv[2],json_encode(['now'=>$now,'originalMethods'=>$methods,'referenceWarnings'=>$warnings,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
