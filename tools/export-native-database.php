<?php

namespace LaravelDotnetReference;

use Illuminate\Validation\DatabasePresenceVerifierInterface;
use Illuminate\Validation\Rules\Unique;
use Illuminate\Validation\Rules\Exists;
use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
require __DIR__.'/reference-validation/database-verifier.php';
class NativeDatabaseValidator extends RecordingValidator
{
    public ?RecordingDatabaseVerifier $recordedVerifier=null;
    public function setPresenceVerifier(\Illuminate\Validation\PresenceVerifierInterface $verifier){$this->recordedVerifier=$verifier;parent::setPresenceVerifier($verifier);}
}
class NativeDatabaseCases extends FilePresenceCases
{
    protected function convert($value){
        if($value instanceof Stringable)return ['$stringable'=>(string)$value];
        if($value instanceof \Closure)return ['$callback'=>true];
        if(is_float($value)&&!is_finite($value))return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        if($value instanceof Unique||$value instanceof Exists)return ['$database'=>$value instanceof Unique?'unique':'exists','declaration'=>(string)$value,'callbacks'=>count($value->queryConditions())];
        return parent::convert($value);
    }
    public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Pinned database assertion failed '.$this->method);$this->capture();}
    public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Pinned database assertion failed '.$this->method);$this->capture();}
    private function capture(){
        $v=RecordingValidator::$last;$verifier=$v->recordedVerifier;
        $verifier?->verify();
        $calls=$verifier?->calls??[];
        // PHP generates a process-specific placeholder hash for literal dots/stars.
        // Normalize only those inferred column tokens, preserving the protected name.
        foreach($calls as &$call)$call['column']=preg_replace('/__(dot|asterisk)__[A-Za-z0-9]{16}/','__$1__{placeholder}',$call['column']);unset($call);
        $this->rows[]=['source'=>$this->method,'input'=>$this->convert($v->originalData),'rules'=>$this->convert($v->originalRules),'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errors'=>$v->messages()->toArray(),'calls'=>$this->convert($calls)];
    }
    public function run(array $input,array $rules,int $count,int $multi){
        $v=new NativeDatabaseValidator($this->getIlluminateArrayTranslator(),$input,$rules);$v->setPresenceVerifier(new RecordingDatabaseVerifier($count,$multi));
        $actual=$v->passes();if($actual)$this->assertTrue($actual);else $this->assertFalse($actual);
    }
    public function parameterError(array $input,array $rules){
        $v=new NativeDatabaseValidator($this->getIlluminateArrayTranslator(),$input,$rules);$v->setPresenceVerifier(new RecordingDatabaseVerifier);
        try{$v->passes();throw new \RuntimeException('Expected database parameter error');}
        catch(\InvalidArgumentException $error){$this->rows[]=['source'=>$this->method,'input'=>$this->convert($input),'rules'=>$rules,'exception'=>$error->getMessage()];}
    }
}
$methods=['testValidateUnique','testValidateUniqueAndExistsSendsCorrectFieldNameToDBWithArrays','testValidationExists','testValidationExistsIsNotCalledUnnecessarily'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$declarations='';
foreach($methods as $method){
 if(!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:(?:public|protected) function|#\[)|\n\})/s',$source,$match))throw new \RuntimeException('Missing pinned method '.$method);
 $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\NativeDatabaseValidator as Validator; use Illuminate\Validation\DatabasePresenceVerifierInterface; use Illuminate\Validation\Rules\Unique; use Illuminate\Validation\Rules\Exists; class ReplayNativeDatabase extends NativeDatabaseCases {'.$declarations.'}');
$cases=new ReplayNativeDatabase;
foreach($methods as $method){$cases->method=$method;$cases->$method();}$originalCount=count($cases->rows);
$path=$argv[1].'/database-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'photo.png',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[false],[true],[0],[1],['0'],['1'],['foo'],[1.25],[NAN],[INF],[[]],[['foo','foo']],[['foo','bar']],[[1,'1',true]],[[false,null,'']],[['a'=>'foo','b'=>'foo']],[$file],[new Stringable('foo')],[[$file,$file]],[[new Stringable('foo'),'foo']]];
$cases->method='nativeDatabaseScalarArrayAndGuards';
foreach($states as $state)foreach(['exists:users','exists:connection.users,email','exists:users,email,status,active','unique:users','unique:connection.users,email','unique:users,email,NULL,id,status,active','nullable|exists:users','sometimes|unique:users','string|exists:users','exclude|exists:users'] as $rule)foreach([0,1,2] as $count){$input=[];if(count($state))$input['email']=$state[0];$cases->run($input,['email'=>$rule],$count,$count);}
// The pinned implementation passes absent bracketed IDs to strtolower before keeping null.
set_error_handler(function($severity,$message){return $severity===E_DEPRECATED&&str_starts_with($message,'strtolower(): Passing null to parameter #1');});
$cases->method='nativeDatabaseIgnoreIds';
foreach([null,false,true,0,1,'+1','001','null','NULL',"a\\b",'a\\0b',1.25] as $id)foreach(['unique:users,email,[id]','unique:users,email,prefix[id]suffix,id','unique:users,email,NULL,id','unique:users,NULL,+1','unique:users,email,null'] as $rule)$cases->run(['email'=>'foo','id'=>$id],['email'=>$rule],0,0);
$cases->method='nativeDatabaseWildcardColumnsAndParameters';
foreach([0,1] as $count)foreach([
 [['users'=>[['id'=>1,'email'=>'foo'],['id'=>2,'email'=>'bar']]],['users.*.email'=>'unique:users,email,[users.*.id]']],
 [['users'=>['foo','bar']],['users.*'=>'exists:users']],
 [['users'=>['1e2'=>'foo','-1'=>'bar']],['users.*'=>'exists:users']],
 [['profile'=>['email'=>'foo']],['profile.email'=>'exists:users']],
 [['profile.email'=>'foo'],['profile\\.email'=>'unique:users']],
 [['rows'=>[['id'=>1,'email'=>'foo'],['id'=>2,'email'=>'bar']]],['rows.*.email'=>'unique:tenant*.users,email,[rows.*.id],id,scope,row*']],
] as [$input,$rules])$cases->run($input,$rules,$count,$count);
$cases->method='nativeDatabaseMissingParameters';
foreach(['exists','unique'] as $rule)foreach([['email'=>'foo'],['email'=>null],['email'=>[]]] as $input)$cases->parameterError($input,['email'=>$rule]);
restore_error_handler();
foreach($cases->rows as &$row){$row['templates']=[];foreach(['exists','unique','string','integer'] as $name)$row['templates'][$name]='validation.'.$name;}unset($row);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
