<?php
namespace LaravelDotnetReference;
$batchRetryReplay=true;require __DIR__.'/export-queue-retries.php';
foreach($manifest['fixtures']['failed-job-listing']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class ListingTrace { public static array $runs=[],$providerRows=[],$rows=[]; }
class ListingProviderDouble extends RetryProviderDouble {
    public function all(){return ListingTrace::$providerRows=parent::all();}
}
SqsDoubles::$factories[\Illuminate\Queue\Failed\FailedJobProviderInterface::class]=fn()=>new ListingProviderDouble;
class ObservedListingCommand extends \Illuminate\Queue\Console\ListFailedCommand {
    protected function getFailedJobs(){return ListingTrace::$rows=parent::getFailedJobs();}
    public function run(\Symfony\Component\Console\Input\InputInterface $input,\Symfony\Component\Console\Output\OutputInterface $output):int {
        $code=null;$failure=null;
        try{return$code=parent::run($input,$output);}
        catch(\Throwable $error){$failure=$error->getMessage();throw$error;}
        finally{
            $text=$output->fetch();$output->write($text,false,\Symfony\Component\Console\Output\OutputInterface::OUTPUT_RAW);
            ListingTrace::$runs[]=['queue'=>$input->getOption('queue'),'json'=>$input->getOption('json'),'output'=>$text,'exitCode'=>$code,'error'=>$failure];
        }
    }
}
foreach(['ListFailedCommandTest','QueueListFailedCommandTest']as$file){
    $source=file_get_contents($argv[1].'/'.$file.'.php');
    $source=str_replace('use Illuminate\\Queue\\Console\\ListFailedCommand;','use LaravelDotnetReference\\ObservedListingCommand as ListFailedCommand;',$source);
    $source=str_replace('use Illuminate\\Foundation\\Application;','use LaravelDotnetReference\\RetryReferenceApplication as Application;',$source);
    eval(substr($source,5));
}
function resetListing(){ListingTrace::$runs=[];ListingTrace::$providerRows=[];ListingTrace::$rows=[];RetryTrace::$calls=[];RetryTrace::$assertions=[];SqsDoubles::$created=[];}
function listingObservation(){return ['runs'=>ListingTrace::$runs,'providerRows'=>ListingTrace::$providerRows,'rows'=>array_values(ListingTrace::$rows),'calls'=>RetryTrace::$calls,'assertions'=>RetryTrace::$assertions];}
$cases=[];
foreach([\Illuminate\Tests\Queue\ListFailedCommandTest::class,\Illuminate\Tests\Queue\QueueListFailedCommandTest::class]as$class)
    foreach(get_class_methods($class)as$method){if(!str_starts_with($method,'test'))continue;resetListing();$test=new$class;$test->$method();SqsDoubles::verifyAll();$cases[]=['source'=>$method,...listingObservation()];}
function listingRow($id,$queue,$payload){return ['id'=>$id,'connection'=>'database','queue'=>$queue,'payload'=>is_string($payload)?$payload:json_encode($payload,JSON_THROW_ON_ERROR),'exception'=>'Exception: example','failed_at'=>'2026-01-01 00:00:00'];}
$policies=[];
foreach(['empty-text','raw-handler','zero-display-name','missing-name','numeric-queue','zero-queue','null-command','nonstring-display-name','opaque-command']as$name){
    resetListing();$app=new RetryReferenceApplication;$failer=SqsDoubles::for(\Illuminate\Queue\Failed\FailedJobProviderInterface::class);$input=['--json'=>true];
    $payload=['job'=>'App\\Handler@fire','displayName'=>'IgnoredDisplay','data'=>['command'=>'O:10:"App\\Legacy":0:{}']];
    $rows=[listingRow(1,'default',$payload)];
    if($name==='empty-text'){$rows=[];$input=[];}
    elseif($name==='raw-handler')$rows=[listingRow(1,'default',['job'=>'App\\Handler@fire','displayName'=>'IgnoredDisplay'])];
    elseif($name==='zero-display-name'){$payload['displayName']='0';$rows=[listingRow(1,'default',$payload)];}
    elseif($name==='missing-name')$rows=[listingRow(1,'default',[])];
    elseif(in_array($name,['numeric-queue','zero-queue'])){$rows=[listingRow(1,'1',$payload),listingRow(2,'01',$payload),listingRow(3,'other',$payload)];$input['--queue']=$name==='numeric-queue'?'01':'0';}
    elseif($name==='null-command'){$payload['data']['command']=null;$rows=[listingRow(1,'default',$payload)];}
    elseif($name==='nonstring-display-name'){$payload['displayName']=42;$rows=[listingRow(1,'default',$payload)];}
    elseif($name==='opaque-command'){$payload['displayName']='';$payload['data']['command']='opaque-ciphertext-without-quotes';$rows=[listingRow(1,'default',$payload)];}
    $failer->expects('all')->returns($rows);$app->instance('queue.failer',$failer);
    $command=new ObservedListingCommand;$command->setLaravel($app);$command->run(new \Symfony\Component\Console\Input\ArrayInput($input),new \Symfony\Component\Console\Output\BufferedOutput);
    SqsDoubles::verifyAll();$policies[]=['name'=>$name,...listingObservation()];
}
file_put_contents($argv[2],json_encode(['reference'=>'All eight original ListFailedCommandTest/QueueListFailedCommandTest methods plus nine native listing policies. Import adapters observe native projection/output and bypass application bootstrap; original JSON/text assertions and strict provider calls execute unchanged. Structured row keys are normalized to values for replay.','cases'=>$cases,'policies'=>$policies],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
