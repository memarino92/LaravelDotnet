<?php

namespace LaravelDotnetReference;

require $argv[3];
if(hash_file('sha256',(new \ReflectionClass(\Illuminate\Support\Traits\Macroable::class))->getFileName())!==hash_file('sha256',$argv[1].'/Macroable.php'))throw new \RuntimeException('Installed Macroable differs from pinned source.');
$macroEvents=[];$macroActive=false;$macroDepth=0;$macroMixing=false;$macroDiagnostics=0;
set_error_handler(static function($severity,$message)use(&$macroDiagnostics){if($severity===E_WARNING&&str_contains($message,'Cannot bind an instance to a static closure')){$macroDiagnostics++;throw new \RuntimeException($message);}throw new \RuntimeException('Unexpected macro reference diagnostic: '.$message);});
function macroHost($class){return (new \ReflectionClass($class))->getShortName();}
function macroDefinition($callback){
    if($callback===null)return ['kind'=>'null'];
    if(!$callback instanceof \Closure)return ['kind'=>'invokable'];
    $reflection=new \ReflectionFunction($callback);$captured=$reflection->getStaticVariables();
    if(array_key_exists('value',$captured))return ['kind'=>'constant','value'=>$captured['value']];
    $lines=file($reflection->getFileName());$body=implode('',array_slice($lines,$reflection->getStartLine()-1,$reflection->getEndLine()-$reflection->getStartLine()+1));
    if(str_contains($body,'...$values'))return ['kind'=>'variadic'];
    if(str_contains($body,'$this->methodTwo'))return ['kind'=>'sibling'];
    if(str_contains($body,"protectedVariable.'-'"))return ['kind'=>'appendReceiver'];
    if(str_contains($body,'$this->protectedVariable'))return ['kind'=>'receiver'];
    if(str_contains($body,'static::getProtectedStatic'))return ['kind'=>'staticScope'];
    if(str_contains($body,'$arg1.'))return ['kind'=>'concatenate'];
    if(str_contains($body,"'Hello, '."))return ['kind'=>'greet'];
    if(preg_match("/return '([^']*)';/",$body,$match))return ['kind'=>'constant','value'=>$match[1]];
    throw new \RuntimeException('Unrecognized pinned macro closure: '.$body);
}
trait ObservedMacroable {
    use \Illuminate\Support\Traits\Macroable { macro as private originalMacro; mixin as private originalMixin; hasMacro as private originalHasMacro; flushMacros as private originalFlushMacros; __callStatic as private originalCallStatic; __call as private originalCall; }
    public static function macro($name,$macro){if($GLOBALS['macroActive']&&!$GLOBALS['macroMixing'])$GLOBALS['macroEvents'][]=['op'=>'register','host'=>macroHost(static::class),'name'=>$name,'definition'=>macroDefinition($macro)];static::originalMacro($name,$macro);}
    public static function mixin($mixin,$replace=true){$prior=$GLOBALS['macroMixing'];$GLOBALS['macroMixing']=true;try{static::originalMixin($mixin,$replace);}finally{$GLOBALS['macroMixing']=$prior;}if($GLOBALS['macroActive'])$GLOBALS['macroEvents'][]=['op'=>'mixin','host'=>macroHost(static::class),'replace'=>$replace];}
    public static function hasMacro($name){$result=static::originalHasMacro($name);if($GLOBALS['macroActive']&&!$GLOBALS['macroMixing']&&$GLOBALS['macroDepth']===0)$GLOBALS['macroEvents'][]=['op'=>'has','host'=>macroHost(static::class),'name'=>$name,'expected'=>$result];return $result;}
    public static function flushMacros(){static::originalFlushMacros();if($GLOBALS['macroActive'])$GLOBALS['macroEvents'][]=['op'=>'flush','host'=>macroHost(static::class)];}
    public static function __callStatic($name,$arguments){
        $record=$GLOBALS['macroActive']&&$GLOBALS['macroDepth']===0;$GLOBALS['macroDepth']++;
        try{$result=static::originalCallStatic($name,$arguments);if($record)$GLOBALS['macroEvents'][]=['op'=>'invoke','host'=>macroHost(static::class),'mode'=>'static','name'=>$name,'arguments'=>$arguments,'expected'=>$result];return $result;}
        catch(\Throwable $error){if($record)$GLOBALS['macroEvents'][]=['op'=>'invoke','host'=>macroHost(static::class),'mode'=>'static','name'=>$name,'arguments'=>$arguments,'error'=>str_replace(static::class,macroHost(static::class),$error->getMessage())];throw $error;}
        finally{$GLOBALS['macroDepth']--;}
    }
    public function __call($name,$arguments){
        $record=$GLOBALS['macroActive']&&$GLOBALS['macroDepth']===0;$GLOBALS['macroDepth']++;
        try{$result=$this->originalCall($name,$arguments);if($record)$GLOBALS['macroEvents'][]=['op'=>'invoke','host'=>macroHost(static::class),'mode'=>'instance','name'=>$name,'arguments'=>$arguments,'expected'=>$result];return $result;}
        catch(\Throwable $error){if($record)$GLOBALS['macroEvents'][]=['op'=>'invoke','host'=>macroHost(static::class),'mode'=>'instance','name'=>$name,'arguments'=>$arguments,'error'=>str_replace(static::class,macroHost(static::class),$error->getMessage())];throw $error;}
        finally{$GLOBALS['macroDepth']--;}
    }
}
class MacroCases {
    public ?string $expectedException=null;
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned macro equality failed.');}
    public function assertTrue($actual){$this->assertSame(true,$actual);}
    public function assertFalse($actual){$this->assertSame(false,$actual);}
    public function expectException($class){$this->expectedException=$class;}
}
class_alias(MacroCases::class,'PHPUnit\\Framework\\TestCase');
$source=file_get_contents($argv[1].'/SupportMacroableTest.php');$replay=$argv[1].'/ReplayMacroableTest.php';file_put_contents($replay,str_replace('use Illuminate\\Support\\Traits\\Macroable;','use LaravelDotnetReference\\ObservedMacroable as Macroable;',$source));require $replay;
$class='Illuminate\\Tests\\Support\\SupportMacroableTest';$empty='Illuminate\\Tests\\Support\\EmptyMacroable';$host='Illuminate\\Tests\\Support\\TestMacroable';$mixin='Illuminate\\Tests\\Support\\TestMixin';
$cases=[];$methods=[];
foreach((new \ReflectionClass($class))->getMethods(\ReflectionMethod::IS_PUBLIC) as $method)if(str_starts_with($method->getName(),'test')){
    $macroActive=false;$empty::flushMacros();$host::flushMacros();$macroEvents=[];$instance=new $class;(new \ReflectionMethod($class,'setUp'))->invoke($instance);$macroActive=true;
    try{$method->invoke($instance);if($instance->expectedException!==null)throw new \RuntimeException('Expected source exception was not thrown.');}
    catch(\Throwable $error){if($instance->expectedException===null||!is_a($error,$instance->expectedException))throw $error;}
    $methods[]=$method->getName();$cases[]=['source'=>$method->getName(),'events'=>$macroEvents];
}
class CallableMacro {public function __invoke($value='Default'){return 'object:'.$value;}}
foreach([$empty,$host] as $target)foreach(['static','instance'] as $mode){
    $macroActive=false;$empty::flushMacros();$host::flushMacros();$macroEvents=[];$macroActive=true;$receiver=new $target;
    $target::macro('same',function(){return 'first';});$target::hasMacro('same');$target::hasMacro('SAME');
    $target::macro('same',function(){return 'second';});if($mode==='static')$target::same();else $receiver->same();
    $target::macro('many',function(...$values){return $values;});if($mode==='static')$target::many(1,'two',null);else $receiver->many(1,'two',null);
    $target::macro('callable',new CallableMacro);if($mode==='static')$target::callable();else $receiver->callable('value');
    $target::macro('nothing',null);$target::hasMacro('nothing');$target::mixin(new $mixin,false);$target::mixin(new $mixin,true);$target::flushMacros();$target::hasMacro('same');
    try{if($mode==='static')$target::same();else $receiver->same();}catch(\BadMethodCallException){}
    $cases[]=['source'=>'macroLifecycleMatrix','events'=>$macroEvents];
}
$macroActive=false;$empty::flushMacros();$host::flushMacros();restore_error_handler();
if($macroDiagnostics!==1)throw new \RuntimeException('Unexpected static-closure binding diagnostic count.');
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'diagnostics'=>$macroDiagnostics,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
