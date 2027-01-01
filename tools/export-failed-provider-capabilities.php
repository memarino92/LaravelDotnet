<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['failed-provider-capabilities']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
$capabilities=[];
foreach(['null'=>\Illuminate\Queue\Failed\NullFailedJobProvider::class,'database'=>\Illuminate\Queue\Failed\DatabaseFailedJobProvider::class,'uuid'=>\Illuminate\Queue\Failed\DatabaseUuidFailedJobProvider::class,'file'=>\Illuminate\Queue\Failed\FileFailedJobProvider::class,'dynamodb'=>\Illuminate\Queue\Failed\DynamoDbFailedJobProvider::class]as$kind=>$class)
 $capabilities[$kind]=['countable'=>is_a($class,\Illuminate\Queue\Failed\CountableFailedJobProvider::class,true),'prunable'=>is_a($class,\Illuminate\Queue\Failed\PrunableFailedJobProvider::class,true)];
$provider=new \Illuminate\Queue\Failed\NullFailedJobProvider;$results=[];
foreach(['{}','invalid-json','{"uuid":"ignored"}']as$payload)$results[]=$provider->log('db','q',$payload,new \Exception('ignored'));
file_put_contents($argv[2],json_encode(['reference'=>'Production null provider observations and native capability interfaces; no original unit test class exists for the null provider','capabilities'=>$capabilities,'null'=>['log'=>$results,'ids'=>$provider->ids(),'filteredIds'=>$provider->ids('q'),'all'=>$provider->all(),'find'=>$provider->find('missing'),'forget'=>$provider->forget('missing'),'forgetNull'=>$provider->forget(null),'flush'=>$provider->flush(12,'q'),'count'=>$provider->count(),'filteredCount'=>$provider->count('db','q')]],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
