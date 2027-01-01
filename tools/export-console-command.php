<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-command'];
foreach ($spec['runtimeFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new \RuntimeException('Pinned native command source changed: '.$file);
require $argv[1].'/CreatesAnsweredOutputStyles.php';
require $argv[1].'/CommandTest.php';
function commandObservation($source,$command) {
    $definition=$command->getDefinition();
    return ['source'=>$source,'name'=>$command->getName(),'aliases'=>$command->getAliases(),'hidden'=>$command->isHidden(),'description'=>$command->getDescription(),'help'=>$command->getHelp(),'usages'=>$command->getUsages(),
        'arguments'=>array_values(array_map(fn($argument)=>['name'=>$argument->getName(),'required'=>$argument->isRequired(),'array'=>$argument->isArray(),'description'=>$argument->getDescription(),'default'=>$argument->getDefault()],$definition->getArguments())),
        'options'=>array_values(array_map(fn($option)=>['name'=>$option->getName(),'shortcut'=>$option->getShortcut(),'acceptValue'=>$option->acceptValue(),'valueRequired'=>$option->isValueRequired(),'valueOptional'=>$option->isValueOptional(),'array'=>$option->isArray(),'negatable'=>$option->isNegatable(),'description'=>$option->getDescription(),'default'=>$option->getDefault()],$definition->getOptions()))];
}
$metadata=[commandObservation('base-command',new \Illuminate\Console\Command)];
foreach (get_declared_classes() as $class) {
    $reflection=new \ReflectionClass($class);
    if (!$reflection->isAnonymous() && $reflection->isSubclassOf(\Illuminate\Console\Command::class) && $reflection->getFileName()===realpath($argv[1].'/CommandTest.php'))
        $metadata[]=commandObservation($reflection->getShortName(),new $class);
}
preg_match_all('/public function (test\w+)\(/',file_get_contents($argv[1].'/CommandTest.php'),$inventory);
file_put_contents($argv[2],json_encode(['reference'=>'Seven production command metadata observations use the actual base command and named command fixtures declared by the original test source. Metadata observations do not execute handlers or emulate command execution. The separate full native runner executes all sixteen original methods unchanged, including class resolution, manual definitions, fluent input, IO replacement and single/multi choices. CLR command implementation and counterparts remain in progress.','integrationRunner'=>'tools/test-native-framework.ps1 -Suite console-command','integrationMethods'=>$inventory[1],'metadata'=>$metadata],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
