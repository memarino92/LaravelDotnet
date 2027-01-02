<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-output-channels'];
if(hash_file('sha256',$argv[1].'/ConsoleOutputTest.php')!==$spec['files']['Tests/Output/ConsoleOutputTest.php']) throw new RuntimeException('Original console output tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned output runtime changed: '.$file);
use Symfony\Component\Console\Output\{ConsoleOutput,BufferedOutput,StreamOutput};
use Symfony\Component\Console\Formatter\OutputFormatter;
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR'); putenv('KONSOLE_VERSION'); putenv('IDEA_INITIAL_DIRECTORY');
$streamProperty=new ReflectionProperty(StreamOutput::class,'stream');
$file=fopen($argv[2],'wb'); fwrite($file,"{\"programs\":[\n"); $first=true;
try {
    foreach([false,true] as $tee) foreach([8,16,32,64,128,256] as $verbosity) foreach([false,true] as $decorated) foreach([false,true] as $explicitFormatter) {
        $stdout=fopen('php://memory','w+'); $stderr=fopen('php://memory','w+');
        $formatter=$explicitFormatter?new OutputFormatter():null;
        $output=$tee?new Illuminate\Console\BufferedConsoleOutput($verbosity,$decorated,$formatter):new ConsoleOutput($verbosity,$decorated,$formatter);
        $streamProperty->setValue($output,$stdout); $streamProperty->setValue($output->getErrorOutput(),$stderr); $sections=[]; $frames=[];
        $actions=[['state'],['write','out','<info>one</info>',true,1],['write','err','<error>error</error>',true,1],['fetch'],['fetch'],['errDecorated',!$decorated],['write','out','<info>independent</info>',false,1],['write','err','<info>independent</info>',false,1],['decorated',true],['verbosity',128],['errVerbosity',16],['write','out','verbose',true,64],['write','err','hidden',true,64],['write','err','quiet',true,16],['formatter'],['write','out','<info>shared</info>',true,1],['write','err','<info>shared</info>',true,1],['errDecorated',false],['write','out','<info>shared state</info>',true,1],['replaceError'],['write','err','replacement <info>red</info>',true,1],['decorated',true],['verbosity',32],['write','out','<info>raw</info>',true,2],['write','out','<info>plain</info><unknown>x</unknown>',true,4],['nested','<comment>nested</comment>'],['section','<info>section</info>'],['fetch'],['write','out','tail',false,1],['fetch']];
        foreach($actions as $action) {
            $fetched=null;
            switch($action[0]) {
                case 'write': ($action[1]==='out'?$output:$output->getErrorOutput())->write($action[2],$action[3],$action[4]); break;
                case 'fetch': if($tee) $fetched=$output->fetch(); break;
                case 'errDecorated': $output->getErrorOutput()->setDecorated($action[1]); break;
                case 'decorated': $output->setDecorated($action[1]); break;
                case 'verbosity': $output->setVerbosity($action[1]); break;
                case 'errVerbosity': $output->getErrorOutput()->setVerbosity($action[1]); break;
                case 'formatter': $output->setFormatter(new OutputFormatter(true,['info'=>new Symfony\Component\Console\Formatter\OutputFormatterStyle('red')])); break;
                case 'replaceError': $output->setErrorOutput(new StreamOutput($stderr,256,false)); break;
                case 'nested': (new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$output))->writeln($action[1]); break;
                case 'section': $section=$output->section(); $sections[]=$section; $section->writeln($action[1]); break;
            }
            rewind($stdout); $out=stream_get_contents($stdout); ftruncate($stdout,0); rewind($stdout);
            rewind($stderr); $err=stream_get_contents($stderr); ftruncate($stderr,0); rewind($stderr);
            $frames[]=['action'=>$action,'stdout'=>$out,'stderr'=>$err,'fetched'=>$fetched,'decorated'=>$output->isDecorated(),'errorDecorated'=>$output->getErrorOutput()->isDecorated(),'verbosity'=>$output->getVerbosity(),'errorVerbosity'=>$output->getErrorOutput()->getVerbosity(),'shared'=>$output->getFormatter()===$output->getErrorOutput()->getFormatter()];
        }
        fclose($stdout); fclose($stderr);
        fwrite($file,($first?'':",\n").json_encode(compact('tee','verbosity','decorated','explicitFormatter','frames')+['newline'=>PHP_EOL],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $first=false;
    }
    fwrite($file,"\n],\"buffers\":[\n"); $first=true;
    foreach([8,16,32,64,128,256] as $verbosity) foreach([false,true] as $decorated) foreach([false,true] as $formatterProvided) {
        $output=new BufferedOutput($verbosity,$decorated,$formatterProvided?new OutputFormatter():null); $frames=[];
        foreach([['write','<info>one</info>',false,1],['write','two',true,1],['write','debug',true,256],['fetch'],['fetch'],['write','<info>raw</info>',true,2],['write','<info>plain</info><unknown>x</unknown>',true,4],['fetch']] as $action) {
            if($action[0]==='fetch') $value=$output->fetch(); else {$output->write($action[1],$action[2],$action[3]); $value=null;}
            $frames[]=['action'=>$action,'fetched'=>$value];
        }
        fwrite($file,($first?'':",\n").json_encode(compact('verbosity','decorated','formatterProvided','frames')+['newline'=>PHP_EOL],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $first=false;
    }
    fwrite($file,"\n],\"applications\":[\n"); $first=true;
    foreach(['memory','tee','external'] as $kind) {
        $container=new Illuminate\Foundation\Application; $events=new Illuminate\Events\Dispatcher($container);
        $application=new Illuminate\Console\Application($container,$events,'testing');
        $application->add(new class('buffered') extends Symfony\Component\Console\Command\Command {
            protected function execute(Symfony\Component\Console\Input\InputInterface $input,Symfony\Component\Console\Output\OutputInterface $output): int {$output->writeln('<info>application</info>'); return 7;}
        });
        $stream=fopen('php://memory','w+');
        $output=match($kind) {'memory'=>new BufferedOutput(),'tee'=>new Illuminate\Console\BufferedConsoleOutput(32,false),default=>new StreamOutput($stream,32,false)};
        if($kind==='tee') $streamProperty->setValue($output,$stream);
        $exit=$application->call('buffered',[],$output); $firstFetch=$application->output(); $secondFetch=$application->output();
        $output->write('tail'); $tail=$application->output(); rewind($stream); $stdout=stream_get_contents($stream); fclose($stream);
        fwrite($file,($first?'':",\n").json_encode(compact('kind','exit','firstFetch','secondFetch','tail','stdout')+['newline'=>PHP_EOL],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $first=false;
    }
    fwrite($file,"\n]}\n");
} finally {fclose($file);}
