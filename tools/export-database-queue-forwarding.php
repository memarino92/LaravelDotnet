<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['database-queue-forwarding']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function same($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Native forwarding observation failed: '.json_encode([$expected,$actual]));return $actual;}
function environment($afterCommit=false){
 $app=new \Illuminate\Container\Container;\Illuminate\Container\Container::setInstance($app);$app->instance('events',new \Illuminate\Events\Dispatcher($app));$routes=new \Illuminate\Queue\QueueRoutes;$app->instance('queue.routes',$routes);
 $capsule=new \Illuminate\Database\Capsule\Manager($app);$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$db=$capsule->getConnection();
 $db->getSchemaBuilder()->create('jobs',function($table){$table->increments('id');$table->string('queue');$table->longText('payload');$table->unsignedTinyInteger('attempts');$table->unsignedInteger('reserved_at')->nullable();$table->unsignedInteger('available_at');$table->unsignedInteger('created_at');});
 $transactions=new \Illuminate\Database\DatabaseTransactionsManager;$db->setTransactionManager($transactions);$app->instance('db.transactions',$transactions);
 $queue=new \Illuminate\Queue\DatabaseQueue($db,'jobs','default',60,$afterCommit);$queue->setContainer($app);$queue->setConnectionName('database');
 return [$app,$capsule,$db,new \Illuminate\Queue\QueueManager($app),$queue];
}
\Illuminate\Support\Carbon::setTestNow('2026-01-01 00:00:00');$cases=[];
try {
 [$app,$capsule,$db,$manager,$queue]=environment();
 $manager->forward(['default'=>'default-target','source'=>'destination'],connection:'database');$manager->forward('first','second');$manager->forward('second','third');$manager->forward('connection-only',null,'database');
 $resolution=[];foreach([null,'','0','source','first','connection-only','unchanged']as$value)$resolution[]=$queue->getQueue($value);
 $queue->setConnectionName('other');$resolution[]=$queue->getQueue('source');$resolution[]=$queue->getQueue('first');
 $cases[]=['source'=>'resolution','values'=>same(['default-target','default-target','default-target','destination','second','connection-only','unchanged','source','second'],$resolution)];$capsule->getDatabaseManager()->purge();

 [$app,$capsule,$db,$manager,$queue]=environment();$manager->forward('source','destination','database');
 $queue->push('handler','','source');$queue->later(60,'handler','','source');$queue->pushRaw('{"job":"handler","data":""}','source');$queue->bulk(['handler','handler'],'','source');
 $states=['queues'=>$db->table('jobs')->orderBy('id')->pluck('queue')->all(),'size'=>$queue->size('source'),'pending'=>$queue->pendingSize('source'),'delayed'=>$queue->delayedSize('source'),'reserved'=>$queue->reservedSize('source'),'pendingQueues'=>$queue->pendingJobs('source')->pluck('queue')->all(),'delayedQueues'=>$queue->delayedJobs('source')->pluck('queue')->all()];
 $cases[]=['source'=>'storage-and-inspection','values'=>same(['queues'=>array_fill(0,5,'destination'),'size'=>5,'pending'=>4,'delayed'=>1,'reserved'=>0,'pendingQueues'=>array_fill(0,4,'destination'),'delayedQueues'=>['destination']],$states)];
 $job=$queue->pop('source');$reserved=['queue'=>$job->getQueue(),'attempts'=>$job->attempts(),'reserved'=>$queue->reservedSize('source')];$job->release(0);$retry=$queue->pop('source');$reserved['retryQueue']=$retry->getQueue();$reserved['cleared']=$queue->clear('source');$reserved['remaining']=$queue->totalSize();
 $cases[]=['source'=>'reserve-release-clear','values'=>same(['queue'=>'destination','attempts'=>1,'reserved'=>1,'retryQueue'=>'destination','cleared'=>5,'remaining'=>0],$reserved)];$capsule->getDatabaseManager()->purge();

 [$app,$capsule,$db,$manager,$queue]=environment();$manager->forward('first','second');$manager->forward('second','third');$hooks=[];
 \Illuminate\Queue\Queue::createPayloadUsing(function($connection,$name)use(&$hooks){$hooks[]=$name;return [];});
 try{$queue->push('handler','','first');$queue->bulk(['handler'],'','first');}finally{\Illuminate\Queue\Queue::createPayloadUsing(null);}
 $cases[]=['source'=>'single-hop-and-bulk-payload','values'=>same(['queues'=>['second','second'],'payloadQueues'=>['second','third']],['queues'=>$db->table('jobs')->orderBy('id')->pluck('queue')->all(),'payloadQueues'=>$hooks])];
 $db->table('jobs')->delete();$queue->pushRaw('{"job":"handler","data":""}','first');$queue->pushRaw('{"job":"handler","data":""}','second');$job=$queue->pop('first');
 $cases[]=['source'=>'chained-reservation','values'=>same(['jobQueue'=>'second','recordQueue'=>'third','remainingPending'=>1],['jobQueue'=>$job->getQueue(),'recordQueue'=>$db->table('jobs')->whereNotNull('reserved_at')->value('queue'),'remainingPending'=>$queue->pendingSize('first')])];$capsule->getDatabaseManager()->purge();

 [$app,$capsule,$db,$manager,$queue]=environment();$manager->forward('first','second');$queue->pushRaw('{"job":"handler","data":""}','first');$job=$queue->pop('first');$manager->forward('second','third');$job->release(0);
 $cases[]=['source'=>'release-applies-current-route','values'=>same(['queues'=>['third'],'sourceSize'=>0,'destinationSize'=>1],['queues'=>$db->table('jobs')->pluck('queue')->all(),'sourceSize'=>$queue->size('first'),'destinationSize'=>$queue->size('second')])];$capsule->getDatabaseManager()->purge();

 [$app,$capsule,$db,$manager,$queue]=environment(true);$manager->forward('source','before');$hooks=[];$events=[];
 \Illuminate\Queue\Queue::createPayloadUsing(function($connection,$name)use(&$hooks){$hooks[]=$name;return [];});$app['events']->listen(\Illuminate\Queue\Events\JobQueueing::class,function($event)use(&$events){$events[]=$event->queue;});
 try{$db->beginTransaction();$queue->push('handler','','source');$queue->bulk(['handler'],'','source');$before=$queue->totalSize();$manager->forward('source','after');$db->commit();}finally{\Illuminate\Queue\Queue::createPayloadUsing(null);}
 $cases[]=['source'=>'after-commit-routing','values'=>same(['before'=>0,'queues'=>['after','before'],'payloadQueues'=>['before','before'],'eventQueues'=>['source']],['before'=>$before,'queues'=>$db->table('jobs')->orderBy('id')->pluck('queue')->all(),'payloadQueues'=>$hooks,'eventQueues'=>$events])];$capsule->getDatabaseManager()->purge();
}finally{\Illuminate\Support\Carbon::setTestNow();\Illuminate\Queue\Queue::createPayloadUsing(null);\Illuminate\Container\Container::setInstance(null);}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned production QueueManager/QueueRoutes/DatabaseQueue with real SQLite and transaction manager; additional observations, not original upstream unit methods','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
