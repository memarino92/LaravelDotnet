<?php

namespace LaravelDotnetReference;

use Illuminate\Validation\Rules\Enum as EnumRule;
use Illuminate\Tests\Validation\Fixtures\StringStatus;
use Illuminate\Tests\Validation\Fixtures\IntegerStatus;
use Illuminate\Tests\Validation\Fixtures\PureEnum;
use Illuminate\Support\Stringable;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
require $argv[1].'/Enums.php';
if(hash_file('sha256',(new \ReflectionClass(EnumRule::class))->getFileName())!==hash_file('sha256',$argv[1].'/Enum.php'))throw new \RuntimeException('Installed enum rule differs from pinned source.');
// The provider only needs Arrayable/toArray from Eloquent's ArrayObject wrapper.
class EnumArrayObject extends \ArrayObject implements \Illuminate\Contracts\Support\Arrayable { public function toArray(){return $this->getArrayCopy();} }
if(!class_exists('Illuminate\Database\Eloquent\Casts\ArrayObject'))class_alias(EnumArrayObject::class,'Illuminate\Database\Eloquent\Casts\ArrayObject');
function resolve($binding){if($binding!=='translator')throw new \RuntimeException('Unsupported enum binding');return new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en');}
enum NumericStringStatus:string {case zero='0';case one='1';case fraction='1.5';case big='1.0E+20';case infinity='INF';case not_a_number='NAN';case minimum='-9223372036854775808';}
enum IntegerZeroStatus:int {case zero=0;case one=1;}
class NativeEnumCases extends FilePresenceCases
{
    public array $strings=[];
    public function descriptor(EnumRule $rule){
        $read=fn($name)=>(new \ReflectionProperty(EnumRule::class,$name))->getValue($rule);
        return ['$enumRule'=>(new \ReflectionClass($read('type')))->getShortName(),'only'=>array_map(fn($case)=>$case->name,$read('only')),'except'=>array_map(fn($case)=>$case->name,$read('except'))];
    }
    public function convert($value){
        if($value instanceof EnumRule)return $this->descriptor($value);
        if($value instanceof \UnitEnum)return ['$enum'=>(new \ReflectionClass($value))->getShortName(),'case'=>$value->name];
        if($value instanceof Stringable)return ['$stringable'=>(string)$value];
        if($value instanceof \stdClass)return ['$object'=>true];
        if(is_float($value)&&!is_finite($value))return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        return parent::convert($value);
    }
    public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Pinned enum message assertion failed '.$this->method);parent::assertSame($actual,$actual);}
    public function assertSame($expected,$actual){
        if($expected!==$actual)throw new \RuntimeException('Pinned enum assertion failed '.$this->method);
        if(is_bool($actual)){parent::assertTrue(true);return;}
        parent::assertSame($expected,$actual);
    }
    public function stringCase(EnumRule $rule){$text=(string)$rule;$this->strings[]=['source'=>$this->method,'rule'=>$this->descriptor($rule),'expected'=>$text];return $text;}
    public function run(array $input,array $rules){$v=new RecordingValidator($this->getIlluminateArrayTranslator(),$input,$rules);$actual=$v->passes();if($actual)$this->assertTrue($actual);else $this->assertFalse($actual);}
}
$source=file_get_contents($argv[1].'/ValidationEnumRuleTest.php');
preg_match_all('/    public (?:static )?function (\w+)\(/',$source,$names);$declarations='';
foreach($names[1] as $method){
 if(!preg_match('/    public (?:static )?function '.preg_quote($method,'/').'\(.*?\)\s*(?::\s*\w+)?\s*\{.*?(?=\n    (?:(?:public|protected) (?:static )?function|#\[)|\n\})/s',$source,$match))throw new \RuntimeException('Missing pinned enum method '.$method);
 $declarations.=str_replace('(string) $rule','$this->stringCase($rule)',$match[0])."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; use Illuminate\Contracts\Support\Arrayable; use Illuminate\Database\Eloquent\Casts\ArrayObject; use Illuminate\Support\Collection; use Illuminate\Validation\Rules\Enum; use Illuminate\Tests\Validation\Fixtures\StringStatus; use Illuminate\Tests\Validation\Fixtures\IntegerStatus; use Illuminate\Tests\Validation\Fixtures\PureEnum; class ReplayNativeEnum extends NativeEnumCases {'.$declarations.'}');
$cases=new ReplayNativeEnum;$cases->includeErrorKeys=true;$cases->messageRules=['required','string'];
foreach($names[1] as $method){
 if(!str_starts_with($method,'test'))continue;$cases->method=$method;
 if(in_array($method,['testValidationPassesWhenOnlyCasesProvided','testValidationPassesWhenExceptCasesProvided']))foreach(ReplayNativeEnum::conditionalCasesDataProvider() as $row)$cases->$method(...$row);
 else $cases->$method();
}
$originalCount=count($cases->rows);
$cases->method='nativeEnumTypesAndRestrictions';
$states=[[],[null],[''],[' '],['pending'],['done'],['DONE'],['one'],['1'],['1.5'],['1e0'],[0],[1],[2],[1.5],[1e20],[NAN],[INF],[false],[true],[[]],[['pending']],[StringStatus::pending],[IntegerStatus::done],[PureEnum::one],[new Stringable('pending')],[new Stringable('1')],[new \stdClass],[-9223372036854775808.0],[-0.0],['1.0E+20'],['INF'],['NAN']];
set_error_handler(function($severity,$message){return $severity===E_DEPRECATED&&str_starts_with($message,'Implicit conversion from float');});
foreach([StringStatus::class,IntegerStatus::class,PureEnum::class,NumericStringStatus::class,IntegerZeroStatus::class] as $type){
 $restrictions=[['only'=>[],'except'=>[]],['only'=>[$type::cases()[0]],'except'=>[$type::cases()[0]]]];
 foreach($type::cases() as $case){$restrictions[]=['only'=>[$case],'except'=>[]];$restrictions[]=['only'=>[],'except'=>[$case]];}
 foreach($restrictions as $restriction)$cases->stringCase((new EnumRule($type))->only($restriction['only'])->except($restriction['except']));
 foreach($states as $state)foreach($restrictions as $restriction){
  $rule=(new EnumRule($type))->only($restriction['only'])->except($restriction['except']);
  $input=[];if(count($state))$input['status']=$state[0];$cases->run($input,['status'=>[$rule]]);
 }
}
$cases->method='nativeEnumGuardsAndWildcards';
foreach([[],[null],[''],['pending'],['invalid'],[StringStatus::done]] as $state)foreach(['nullable','sometimes','required','bail'] as $guard){$input=[];if(count($state))$input['status']=$state[0];$cases->run($input,['status'=>[$guard,new EnumRule(StringStatus::class),'string']]);}
$cases->run(['rows'=>[['status'=>StringStatus::done],['status'=>'pending'],['status'=>'invalid']]],['rows.*.status'=>[(new EnumRule(StringStatus::class))->only(StringStatus::done)]]);
restore_error_handler();
foreach($cases->rows as &$row)$row['rules']=$cases->convert($row['rules']);unset($row);
// PHP class message keys map to the port's stable enum rule name.
foreach($cases->rows as &$row)if(isset($row['customMessages'])){$messages=[];foreach($row['customMessages'] as $key=>$value)$messages[str_replace('Illuminate\\Validation\\Rules\\Enum','enum',$key)]=$value;$row['customMessages']=$messages;}unset($row);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'strings'=>$cases->strings,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
