<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-missing-input'];
foreach ($spec['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned prompt source changed: '.$file);
if (hash_file('sha256',$argv[1].'/PromptsForMissingInputTest.php')!==$spec['files']['tests/Console/PromptsForMissingInputTest.php']) throw new RuntimeException('Original prompt tests changed.');
require $argv[1].'/PromptsForMissingInputTest.php';
$test=new Illuminate\Tests\Console\PromptsForMissingInputTest('testDidReceiveOptionsReturnsFalseWhenAllOptionsMatchTheirDefaults');
$factory=new ReflectionMethod($test,'makeStub'); $cases=[];
$requests=[[],['--force'=>false,'--name'=>'default-name']];
foreach (['force','name'] as $option) foreach ([null,false,true,0,1,'0','1','','default-name','changed',[],['a','b']] as $value) $requests[]=['--'.$option=>$value];
foreach ($requests as $parameters) {
    $stub=$factory->invoke($test); $input=new Symfony\Component\Console\Input\ArrayInput($parameters,$stub->getDefinition());
    $cases[]=compact('parameters')+['changed'=>$stub->didReceiveOptions($input)];
}
class ArrayOptionDefaults {
    use Illuminate\Console\Concerns\PromptsForMissingInput { didReceiveOptions as public; }
    public function getDefinition() { return new Symfony\Component\Console\Input\InputDefinition([new Symfony\Component\Console\Input\InputOption('tags',null,12,'',['a','b'])]); }
}
foreach ([[],['--tags'=>['a','b']],['--tags'=>['b','a']],['--tags'=>[]],['--tags'=>['a','b','c']],['--tags'=>[0=>'a',2=>'b']],['--tags'=>['a',true]]] as $parameters) {
    $stub=new ArrayOptionDefaults; $input=new Symfony\Component\Console\Input\ArrayInput($parameters,$stub->getDefinition());
    $cases[]=compact('parameters')+['array'=>true,'changed'=>$stub->didReceiveOptions($input)];
}
file_put_contents($argv[2],json_encode(['reference'=>'Original Laravel PromptsForMissingInputTest stub and the actual trait with array defaults; values are compared strictly, not by option presence.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
