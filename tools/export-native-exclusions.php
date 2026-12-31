<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
require __DIR__.'/reference-validation/native-output.php';
class NativeExclusionCases extends NativeValidatedCases
{
    public function getIlluminateArrayTranslator(){return new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en');}
    public function assertTrue($actual,$message=''){if($actual!==true)throw new \RuntimeException($this->method.': '.$message);$this->capture();}
    public function assertFalse($actual,$message=''){if($actual!==false)throw new \RuntimeException($this->method.': '.$message);$this->capture();}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned exclusion assertion failed in '.$this->method);$this->capture();}
    private function capture(){
        $v=RecordingValidator::$last;
        $row=['source'=>$this->method,'input'=>$this->convert($v->originalData),'rules'=>$v->originalRules,'prune'=>$v->excludeUnvalidatedArrayKeys];
        if($v->messages()->isEmpty())$row['expected']=$this->convert($v->validated());else $row['errors']=$v->messages()->toArray();
        $this->rows[]=$row;
    }
    public function parameterError(array $input,string $rule){
        $v=new RecordingValidator($this->getIlluminateArrayTranslator(),$input,['upload'=>$rule]);
        try{$v->passes();throw new \RuntimeException('Expected parameter error');}
        catch(\InvalidArgumentException $error){$this->rows[]=['source'=>$this->method,'input'=>$this->convert($input),'rules'=>['upload'=>$rule],'prune'=>false,'exception'=>$error->getMessage()];}
    }
}
$providers=['providesPassingExcludeIfData','providesFailingExcludeIfData','providesPassingExcludeData'];
$methods=['testExcludeIf','testExcludeIfWhenValidationFails','testExclude','testExcludeBeforeADependentRule','testExcludingArrays','testExcludeUnless','testExcludeWithout','testExcludedAttributesDoNotExcludeAttributesSharingTheirName'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$declarations='';
foreach([...$providers,...$methods] as $method){
    if(!preg_match('/    public (?:static )?function '.preg_quote($method,'/').'\([^)]*\)\s*\{.*?(?=\n    (?:public|protected) (?:static )?function|\n\})/s',$source,$match))throw new \RuntimeException('Missing pinned method '.$method);
    $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeExclusion extends NativeExclusionCases {'.$declarations.'}');
$cases=new ReplayNativeExclusion;
foreach(['testExcludeIf'=>'providesPassingExcludeIfData','testExcludeIfWhenValidationFails'=>'providesFailingExcludeIfData','testExclude'=>'providesPassingExcludeData'] as $method=>$provider){$cases->method=$method;foreach(ReplayNativeExclusion::$provider() as $row)$cases->$method(...$row);}
foreach(array_slice($methods,3) as $method){$cases->method=$method;$cases->$method();}$originalCount=count($cases->rows);
$path=$argv[1].'/exclusion-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'photo.png',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],[false],[true],[0],[1],['0'],['1'],['true'],['false'],['null'],['NULL'],[[]],[['photo']],[$file],[new Stringable('photo')],[NAN],[INF]];
$targets=[[],[null],[''],['photo'],[$file],[['photo'=>$file,'secret'=>'private']]];
$patterns=['exclude','exclude_if:other,true','exclude_if:other,false','exclude_if:other,null','exclude_if:other,','exclude_if:other,""','exclude_unless:other,true','exclude_unless:other,null','exclude_unless:other,','exclude_with:other','exclude_without:other','exclude_without:other,absent','exclude_with:other,absent'];
$cases->method='nativeExclusionTypesAndGuards';
foreach($states as $state)foreach($targets as $target)foreach($patterns as $rule){
    $input=[];if(count($state))$input['other']=$state[0];if(count($target))$input['upload']=$target[0];
    $cases->output($input,['other'=>'nullable','upload'=>[$rule,'required','file']],false);
}
$cases->method='nativeExclusionRuleOrder';
foreach([[],[null],[''],['photo'],[$file]] as $target)foreach([
 ['exclude','required'],['required','exclude'],['string','exclude'],['bail','string','exclude'],['sometimes','exclude','required'],['nullable','exclude','required'],['exclude_if:other,true','file'],['nullable','exclude_unless:other,true','file']
] as $rules)foreach([false,true] as $other){$input=['other'=>$other];if(count($target))$input['upload']=$target[0];$cases->output($input,['other'=>'boolean','upload'=>$rules],false);}
$cases->method='nativeExclusionParameters';
foreach(['exclude_if','exclude_unless','exclude_with','exclude_without','exclude_if:other','exclude_unless:other'] as $rule)foreach([[],['upload'=>null],['upload'=>'photo']] as $input)$cases->parameterError($input,$rule);
$cases->method='nativeExclusionRemovalAndDependencies';
foreach([false,true] as $prune){
 $cases->output(['rows'=>[2=>['keep'=>$file,'drop'=>$file],5=>['keep'=>$file,'drop'=>'text']],'rows_note'=>'keep'],['rows'=>'array','rows.*.drop'=>'exclude','rows.*.keep'=>'file','rows_note'=>'string'],$prune);
 $cases->output(['parent'=>['drop'=>$file,'keep'=>$file],'other'=>null],['parent'=>'array','parent.drop'=>'exclude','parent.keep'=>'file','other'=>'required_with:parent.drop'],$prune);
 $cases->output(['parent'=>['drop'=>$file,'keep'=>$file],'other'=>null],['parent'=>'exclude','parent.drop'=>'file','other'=>'required_with:parent.drop'],$prune);
 $cases->output(['profile.photo'=>$file,'profile'=>['photo'=>$file,'keep'=>'ok']],['profile\\.photo'=>'exclude','profile.photo'=>'file','profile.keep'=>'string'],$prune);
 $cases->output(['profile.photo'=>$file,'profile'=>['photo'=>$file,'keep'=>'ok']],['profile\.photo'=>'exclude|string','profile'=>'array'],$prune);
 $cases->output(['*'=>$file,'star*key'=>$file,'other'=>$file],['*'=>'exclude|string','other'=>'file'],$prune);
 $cases->output(['rows'=>[['enabled'=>true,'photo'=>$file],['enabled'=>false,'photo'=>$file]]],['rows'=>'array','rows.*.enabled'=>'boolean','rows.*.photo'=>'exclude_if:rows.*.enabled,false|file'],$prune);
}
foreach($cases->rows as &$row){$row['templates']=[];foreach(['required','required_if','required_with','required_unless','string','date','file','boolean','array','list','integer','numeric','in'] as $name)$row['templates'][$name]='validation.'.$name;}unset($row);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
