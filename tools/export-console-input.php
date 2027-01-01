<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['console-input']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function inputObservation($source,$arguments,$options){
    $input=new \Illuminate\Console\CommandInput($arguments,$options);
    return ['source'=>$source,'arguments'=>$input->arguments(),'options'=>$input->options(),'all'=>$input->all(),
        'selection'=>$input->all(['user','queue','nested.owner','missing']),
        'only'=>$input->only(['user','queue','missing']),
        'presence'=>array_map(fn($key)=>['key'=>$key,'exists'=>$input->exists($key),'filled'=>$input->filled($key)],['user','queue','force','nil'])];
}
$base='demo {user} {--Q|queue=default} {--t|tag=*first, second} {--f|force} {--v|verbose}';
$bindings=[];
foreach([
    ['defaults',$base,['Taylor']],
    ['long-value',$base,['Taylor','--queue=bulk']],
    ['separate-value',$base,['--queue','bulk','Taylor']],
    ['optional-no-value',$base,['Taylor','--queue']],
    ['explicit-empty',$base,['Taylor','--queue=']],
    ['flag',$base,['Taylor','--force']],
    ['short-value',$base,['Taylor','-Qbulk']],
    ['short-equals',$base,['Taylor','-Q=bulk']],
    ['short-cluster',$base,['Taylor','-fv']],
    ['cluster-with-value',$base,['Taylor','-vfQbulk']],
    ['array-overrides-default',$base,['Taylor','--tag=x','--tag','y']],
    ['bare-array',$base,['Taylor','--tag']],
    ['bare-array-before-flag',$base,['Taylor','--tag','--force']],
    ['end-options',$base,['--','-dash']],
    ['unknown-option',$base,['Taylor','--unknown']],
    ['unknown-shortcut',$base,['Taylor','-z']],
    ['long-abbreviation',$base,['Taylor','--que=bulk']],
    ['flag-with-value',$base,['Taylor','--force=yes']],
    ['missing-argument',$base,[]],
    ['extra-argument',$base,['Taylor','extra']],
    ['required-array','demo {files*}',['a','b']],
    ['missing-required-array','demo {files*}',[]],
    ['optional-array','demo {files?*}',[]],
    ['default-array','demo {files=*a,b}',[]],
    ['array-values-replace-default','demo {files=*a,b}',['x','y']],
    ['negative-token',$base,['-5']],
    ['dash-token',$base,['-']],
    ['negative-option-value','demo {--tries=1}',['--tries=-5']],
    ['separate-negative-option-value','demo {--tries=1}',['--tries','-5']],
    ['repeated-scalar',$base,['Taylor','--queue=a','--queue=b']],
    ['empty-argument',$base,['']],
    ['preserved-value-spaces',$base,[' Taylor ','--queue= bulk ']],
    ['numeric-argument-name','demo {2}',['value']],
    ['argument-option-collision','demo {user} {--user=option}',['argument']],
    ['duplicate-option','demo {--same} {--same=}',[]],
    ['shortcut-collision','demo {--q|one} {--q|two}',[]],
    ['argument-after-array','demo {names*} {tail}',['a','b']],
    ['required-after-optional','demo {first?} {second}',['a','b']],
    ['duplicate-argument','demo {name} {name}',['a','b']],
    ['equal-options','demo {--q|queue=one} {--q|queue=one}',[]],
    ['equal-options-different-descriptions','demo {--q|queue=one : First} {--q|queue=one : Second}',[]],
    ['no-arguments','demo',['extra']],
    ['command-extra','demo {command} {user}',['run','Taylor','extra']],
    ['command-no-arguments','demo {command}',['run','extra']],
    ['zero-command','demo {command}',['0','extra']],
    ['unicode-shortcut','demo {--é|queue=}',['-é']],
    ['unknown-emoji-shortcut','demo',['-😀']],
    ['cluster-emoji-shortcut','demo {--f|force}',['-f😀']],
]as[$source,$signature,$tokens]){
    try{
        [, $arguments,$options]=\Illuminate\Console\Parser::parse($signature);
        $definition=new \Symfony\Component\Console\Input\InputDefinition([...$arguments,...$options]);
        $input=new \Symfony\Component\Console\Input\ArgvInput(['artisan',...$tokens],$definition);
        $bindings[]=['source'=>$source,'signature'=>$signature,'tokens'=>$tokens,'result'=>inputObservation($source,$input->getArguments(),$input->getOptions()),'error'=>null];
    }catch(\LogicException|\RuntimeException $error){$bindings[]=['source'=>$source,'signature'=>$signature,'tokens'=>$tokens,'error'=>['type'=>class_basename($error),'message'=>$error->getMessage()]];}
}
$containers=[];
foreach([
    ['empty',[],[]],
    ['arguments-only',['user'=>'Taylor','nested'=>['owner'=>'argument'],'nil'=>null],[]],
    ['options-only',[],['queue'=>'bulk','force'=>false,'nil'=>null]],
    ['collision',['user'=>'argument','nested'=>['owner'=>'argument']],['user'=>'option','nested'=>['owner'=>'option'],'force'=>false]],
    ['numeric-keys',[2=>'argument'],[5=>'option']],
]as[$source,$arguments,$options])$containers[]=inputObservation($source,$arguments,$options);
$signature=(new \ReflectionClass(\Illuminate\Queue\Console\WorkCommand::class))->getDefaultProperties()['signature'];
class InputWorker extends \Illuminate\Queue\Worker {
    public function __construct() {}
    protected function currentMemoryUsage() { return 100; }
}
class InputWorkCommand extends \Illuminate\Queue\Console\WorkCommand {
    public function workerOptions() { return $this->gatherWorkerOptions(); }
}
$worker=new InputWorker;
$command=new InputWorkCommand($worker,new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore));
$workerInputs=[];
foreach([['--once'],['--once','--memory'],['--once','--memory='],['--once','--timeout'],['--once','--sleep'],['--once','--backoff'],['--once','--delay'],['--once','--timeout='],['--once','--sleep='],['--once','--tries'],['--once','--max-jobs'],['--once','--max-time'],['--once','--rest'],['--once','--stop-when-empty-for'],['--once','--memory=not-a-number'],['--once','--memory=12MB']]as$tokens){
    [, $arguments,$options]=\Illuminate\Console\Parser::parse($signature);
    $input=new \Symfony\Component\Console\Input\ArgvInput(['artisan',...$tokens],new \Symfony\Component\Console\Input\InputDefinition([...$arguments,...$options]));
    $command->setInput($input); $options=$command->workerOptions();
    $workerInputs[]=['tokens'=>$tokens,'arguments'=>$input->getArguments(),'options'=>$input->getOptions(),'workerOptions'=>get_object_vars($options),'memoryExceeded'=>$worker->memoryExceeded($options->memory)];
}
preg_match_all('/public function (test\w+)\(/',file_get_contents($argv[1].'/CommandInputTest.php'),$methods);
file_put_contents($argv[2],json_encode(['reference'=>'Production Laravel Parser and Symfony InputDefinition/ArgvInput bind tokenized argv for a selected command; only the synthetic program-name token is prepended. Actual CommandInput containers expose argument/option merge, selection and presence semantics. Worker input vectors use the genuine WorkCommand signature. Error categories/messages and PHP numeric-array shapes are preserved. The separate full native console-input suite executes all original shared-data contract methods unchanged. These observations do not emulate binding or data access.','integrationRunner'=>'tools/test-native-framework.ps1 -Suite console-input','integrationMethods'=>$methods[1],'bindings'=>$bindings,'containers'=>$containers,'workerSignature'=>$signature,'workerInputs'=>$workerInputs],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
