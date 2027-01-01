<?php
namespace LaravelDotnetReference;
require $argv[3];
require __DIR__.'/console-input-observation.php';
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Pinned PHP required.');
if (\PHPUnit\Runner\Version::id() !== '12.5.8') throw new \RuntimeException('Pinned PHPUnit required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach ([\Illuminate\Console\CommandInput::class=>'illuminate/console/CommandInput.php',\Illuminate\Support\Traits\InteractsWithData::class=>'illuminate/support/Traits/InteractsWithData.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== $manifest['fixtures']['console-input']['installedFiles'][$file]) throw new \RuntimeException('Loaded source differs from pin: '.$class);
date_default_timezone_set('UTC');
$now='2020-02-29T12:34:56.000000+00:00'; \Illuminate\Support\Carbon::setTestNow($now);
$events=[]; $depth=0; $nextId=0; $queryCallbacks=new \WeakMap;
function arguments($arguments) {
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
function observe($receiver,$method,$arguments,$invoke) {
    $record=$GLOBALS['depth']++ === 0;
    try {
        $result=$invoke();
        if ($record) $GLOBALS['events'][]=['op'=>'call','id'=>$receiver->observationId,'method'=>$method,'arguments'=>array_map(native(...),$arguments),'result'=>native($result)];
        return $result;
    } catch (\Throwable $error) {
        if ($record) $GLOBALS['events'][]=['op'=>'call','id'=>$receiver->observationId,'method'=>$method,'arguments'=>array_map(native(...),$arguments),'error'=>class_basename($error)];
        throw $error;
    } finally { $GLOBALS['depth']--; }
}
function orderedArguments($method,$arguments) {
    if (!array_any(array_keys($arguments),fn($key)=>is_string($key))) return $arguments;
    $ordered=[];
    foreach ((new \ReflectionMethod(\Illuminate\Console\CommandInput::class,$method))->getParameters() as $index=>$parameter) {
        if (array_key_exists($index,$arguments)) $ordered[]=$arguments[$index];
        elseif (array_key_exists($parameter->getName(),$arguments)) $ordered[]=$arguments[$parameter->getName()];
        else $ordered[]=$parameter->getDefaultValue();
    }
    return $ordered;
}
$names=['exists','has','hasAny','whenHas','filled','isNotFilled','anyFilled','whenFilled','whenEnum','missing','whenMissing','str','string','boolean','integer','float','clamp','date','interval','uuid','ulid','enum','enums','array','collect','only','except','all'];
$declaration='namespace LaravelDotnetReference; class ObservedInput extends \\Illuminate\\Console\\CommandInput { public int $observationId; public function __construct($data=[]) { parent::__construct($data); $this->observationId=++$GLOBALS["nextId"]; $GLOBALS["events"][]=["op"=>"new-input","id"=>$this->observationId,"attributes"=>native($data)]; }';
foreach ($names as $name) {
    $reflection=new \ReflectionMethod(\Illuminate\Console\CommandInput::class,$name); $return='';
    if ($type=$reflection->getReturnType()) $return=': '.($type->allowsNull() && $type->getName()!=='mixed' ? '?' : '').(!$type->isBuiltin() ? '\\' : '').$type->getName();
    $declaration.='public function '.$name.'(...$arguments)'.$return.' { $arguments=arguments(orderedArguments("'.$name.'",$arguments)); return observe($this,"'.$name.'",$arguments,fn()=>parent::'.$name.'(...$arguments)); }';
}
eval($declaration.'}');
$trait=str_replace("include_once dirname(__DIR__).'/Fixtures/Enums.php';", "include_once __DIR__.'/Enums.php';",file_get_contents($argv[1].'/TestsInteractsWithDataContract.php'));
file_put_contents($argv[1].'/ObservedDataContract.php',$trait); require $argv[1].'/ObservedDataContract.php';
$source=str_replace('use Illuminate\\Console\\CommandInput;', 'use LaravelDotnetReference\\ObservedInput as CommandInput;',file_get_contents($argv[1].'/CommandInputTest.php'));
file_put_contents($argv[1].'/ObservedCommandInputTest.php',$source); require $argv[1].'/ObservedCommandInputTest.php';
preg_match_all('/public function (test\w+)\(/',$source,$inventory);
$cases=[];
foreach ($inventory[1] as $method) {
    $events=[]; $nextId=0;
    $before=\PHPUnit\Framework\Assert::getCount();
    (new \Illuminate\Tests\Console\CommandInputTest($method))->$method();
    $assertions=\PHPUnit\Framework\Assert::getCount()-$before;
    if ($assertions < 1 || !array_any($events,fn($event)=>$event['op']==='call')) throw new \RuntimeException('Original method produced no assertions or observations: '.$method);
    $cases[]=['source'=>$method,'assertions'=>$assertions,'events'=>$events];
}
\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['now'=>$now,'originalMethods'=>$inventory[1],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
