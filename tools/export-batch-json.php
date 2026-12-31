<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['batch-json']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function input($value){
 if($value instanceof \Closure||$value instanceof \Laravel\SerializableClosure\SerializableClosure)return['type'=>'closure'];
 if($value instanceof \DateTimeInterface)return['type'=>'date','value'=>$value->format('Y-m-d\TH:i:s.uP')];
 if($value instanceof \stdClass)return['type'=>'object','entries'=>array_map(fn($key,$item)=>['key'=>$key,'value'=>input($item)],array_keys(get_object_vars($value)),array_values(get_object_vars($value)))];
 if(is_array($value))return['type'=>'array','entries'=>array_map(fn($key,$item)=>['key'=>$key,'value'=>input($item)],array_keys($value),array_values($value))];
 if(is_string($value)&&!mb_check_encoding($value,'UTF-8'))return['type'=>'bytes','value'=>base64_encode($value)];
 if(is_float($value)&&!is_finite($value))return['type'=>'nonfinite','value'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
 if(is_resource($value))return['type'=>'resource'];return$value;
}
$created=\Carbon\CarbonImmutable::parse('2026-01-31T12:00:00.123456+05:45');
$cases=[];
$values=[[],['first','second'],['progress'=>['strlen'],'finally'=>[new \Laravel\SerializableClosure\SerializableClosure(function(){})]],['empty'=>[],'object'=>(object)[],'public-object'=>(object)["a\0b"=>'control'],'list'=>['a','b'],'mixed'=>[2=>'c'],'numeric-text'=>['01'=>'text']],['nested'=>['object'=>(object)['visible'=>true],'date'=>$created],'text'=>'λ/雪','bytes'=>"\xc3\xa9"],['raw'=>"\xff"],['number'=>NAN],['number'=>INF]];
foreach($values as$index=>$options)foreach(['active','cancelled','finished']as$status){
 $batch=new \Illuminate\Support\Testing\Fakes\BatchFake('json','batch',3,2,1,['failed-secret'],$options,$created,$status==='cancelled'?$created->addHour():null,$status==='finished'?$created->addHours(2):null);
 $output=null;$error=null;try{$output=json_decode(json_encode($batch,JSON_THROW_ON_ERROR),false,flags:JSON_THROW_ON_ERROR);}catch(\JsonException$failure){$error=$failure->getCode();}
 $cases[]=['source'=>'batch-json-values','options'=>input($options),'status'=>$status,'output'=>$output,'error'=>$error];
}
$batch=new \Illuminate\Support\Testing\Fakes\BatchFake('json','batch',3,2,1,['failed-secret'],[],$created);$batch->add('added-secret');$batch->delete();$cases[]=['source'=>'fake-json-state','output'=>json_decode(json_encode($batch,JSON_THROW_ON_ERROR),false,flags:JSON_THROW_ON_ERROR)];
$cycle=[];$cycle['self']=&$cycle;$batch=new \Illuminate\Support\Testing\Fakes\BatchFake('json','batch',0,0,0,[],['cycle'=>$cycle],$created);$error=null;try{json_encode($batch,JSON_THROW_ON_ERROR);}catch(\JsonException$failure){$error=$failure->getCode();}$cases[]=['source'=>'recursive-json','error'=>$error];
$resource=fopen('php://memory','w+');$batch=new \Illuminate\Support\Testing\Fakes\BatchFake('json','batch',0,0,0,[],['resource'=>$resource],$created);$error=null;try{json_encode($batch,JSON_THROW_ON_ERROR);}catch(\JsonException$failure){$error=$failure->getCode();}finally{fclose($resource);}$cases[]=['source'=>'resource-json','error'=>$error];
file_put_contents($argv[2],json_encode(['reference'=>'Batch::jsonSerialize through native json_encode with throwing errors','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
